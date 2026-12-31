using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Draws the upper part of the image a second time below a horizontal line, like a reflection in water.
/// </summary>
public sealed class WaterReflectionEffect (IServiceProvider services) : OptionsEffect<WaterReflectionEffect.WaterReflectionData> (services)
{
	public override string Icon => Resources.Icons.EffectsObjectWaterReflection;

	public override string Name => Translations.GetString ("Water Reflection");

	public override string EffectMenuCategory => Translations.GetString ("Object");

	/// <summary>
	/// Returns the first row of the water.
	/// </summary>
	private int GetWaterLine (ImageSurface source)
	{
		if (!Data.StartAtObject)
			return (int) Math.Round (source.Height * Data.Position / 100d);

		ReadOnlySpan<ColorBgra> data = source.GetReadOnlyPixelData ();
		int last = data.Length - 1;
		while (last >= 0 && data[last].A == 0)
			last--;

		return last / source.Width + 1;
	}

	private sealed record WaterLine (int Y);

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		int waterLine = GetRenderData (() => new WaterLine (GetWaterLine (source))).Y;
		int width = source.Width;
		int height = source.Height;
		int waterHeight = Math.Max (1, height - waterLine);

		double stretch = 100d / Data.Height;
		double waveHeight = Data.WaveHeight;
		double waveLength = Data.WaveLength;
		double phase = Data.Phase.ToRadians ().Radians;
		float opacity = Data.Opacity / 100f;
		float fading = Data.Fading / 100f;
		ColorBgra waterColor = Data.WaterColor.ToColorBgra ();
		float waterStrength = Data.WaterStrength / 100f;

		PixelRows.Render (source, destination, area, 1, (y, sourceRow, destinationRow) => {

			if (y < waterLine) {
				sourceRow.CopyTo (destinationRow);
				return;
			}

			// The waves look larger if they are closer, so they grow with the distance from the line.
			double depth = (y - waterLine + 0.5) / waterHeight;
			double scale = 0.25 + 1.5 * depth;
			double angle = 2 * Math.PI * Math.Sqrt (depth) * waterHeight / waveLength + phase;
			double shift = waveHeight * scale * Math.Sin (angle);
			double reflectedY = waterLine - 1 - (y - waterLine) * stretch + 0.5 * waveHeight * scale * Math.Cos (angle);

			ReadOnlySpan<ColorBgra> data = source.GetReadOnlyPixelData ();
			float strength = opacity * (float) (1 - fading * depth);

			for (int i = 0; i < sourceRow.Length; i++) {

				ColorBgra reflection = reflectedY < 0 || reflectedY > waterLine - 0.5
					? ColorBgra.Transparent
					: source.GetBilinearSampleClamped (data, width, height, (float) (area.Left + i + shift), (float) reflectedY);

				reflection = ColorBgra.Lerp (reflection, waterColor.WithOpacity (reflection.A), waterStrength);
				destinationRow[i] = reflection.WithOpacity (strength).DrawnOn (sourceRow[i]);
			}
		});
	}

	public sealed class WaterReflectionData : EffectData
	{
		[Caption ("Start Below the Object")]
		public bool StartAtObject { get; set; } = false;

		[Caption ("Water Line (Percent of the Height)")]
		[MinimumValue (0), MaximumValue (100)]
		public int Position { get; set; } = 60;

		[Caption ("Height of the Reflection")]
		[MinimumValue (10), MaximumValue (200)]
		public int Height { get; set; } = 100;

		[Caption ("Wave Height")]
		[MinimumValue (0), MaximumValue (50)]
		public int WaveHeight { get; set; } = 4;

		[Caption ("Wave Length")]
		[MinimumValue (2), MaximumValue (200)]
		public int WaveLength { get; set; } = 25;

		[Caption ("Phase")]
		public DegreesAngle Phase { get; set; } = new (0);

		[Caption ("Opacity")]
		[MinimumValue (0), MaximumValue (100)]
		public int Opacity { get; set; } = 80;

		[Caption ("Fading")]
		[MinimumValue (0), MaximumValue (100)]
		public int Fading { get; set; } = 50;

		[Caption ("Water Color")]
		public Color WaterColor { get; set; } = new (0.15, 0.35, 0.5);

		[Caption ("Strength of the Water Color")]
		[MinimumValue (0), MaximumValue (100)]
		public int WaterStrength { get; set; } = 20;
	}
}
