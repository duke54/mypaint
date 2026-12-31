using System;
using System.Collections.Immutable;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Lets the image look like polished metal, by letting the brightness rise and fall several times
/// between the dark and the bright parts.
/// </summary>
public sealed class MetallizeEffect (IServiceProvider services) : OptionsEffect<MetallizeEffect.MetallizeData> (services)
{
	public override string Icon => Resources.Icons.EffectsColorMetallize;

	public override string Name => Translations.GetString ("Metallize");

	public override string EffectMenuCategory => Translations.GetString ("Color");

	public override bool IsTileable => false;

	private ImmutableArray<ColorBgra> CreateTable ()
	{
		Color metal = Data.Color;
		var result = ImmutableArray.CreateBuilder<ColorBgra> (256);

		for (int i = 0; i < 256; i++) {
			double position = i / 255d;
			double wave = 0.5 - 0.5 * Math.Cos (2 * Math.PI * Data.Reflections * position);

			// The general brightness is still recognizable.
			double value = Mathematics.Lerp (wave, position, Data.Brightness / 100d);

			// The darkest parts are black and the brightest ones are white, as in a reflection.
			Color color = value < 0.5
				? Color.Lerp (Color.Black, metal, value * 2)
				: Color.Lerp (metal, Color.White, value * 2 - 1);
			result.Add (color.ToColorBgra ());
		}

		return result.MoveToImmutable ();
	}

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		ImmutableArray<ColorBgra> table = CreateTable ();
		double strength = Data.Strength / 100d;

		// Without the blur, single pixels would look like noise.
		using ImageSurface smooth = CairoExtensions.CreateImageSurface (Format.Argb32, source.Width, source.Height);
		if (Data.Smoothness > 0)
			GaussianBlur.Render (source, smooth, area, Data.Smoothness, Data.Smoothness, Threads);
		else
			source.CopyArea (smooth, area);

		int width = source.Width;
		PixelRows.Render (source, destination, area, Threads, (y, sourceRow, destinationRow) => {
			ReadOnlySpan<ColorBgra> smoothRow = smooth.GetReadOnlyPixelData ().Slice (y * width + area.Left, area.Width);
			for (int i = 0; i < sourceRow.Length; i++) {
				ColorBgra color = table[smoothRow[i].ToStraightAlpha ().GetIntensityByte ()];
				destinationRow[i] = ColorBgra.Lerp (sourceRow[i], color.WithOpacity (sourceRow[i].A), strength);
			}
		});
	}

	public sealed class MetallizeData : EffectData
	{
		[Caption ("Reflections")]
		[MinimumValue (1), MaximumValue (10)]
		public int Reflections { get; set; } = 3;

		[Caption ("Smoothness")]
		[MinimumValue (0), MaximumValue (50)]
		public int Smoothness { get; set; } = 3;

		[Caption ("Keep Original Brightness")]
		[MinimumValue (0), MaximumValue (100)]
		public int Brightness { get; set; } = 40;

		[Caption ("Metal Color")]
		public Color Color { get; set; } = new (0.62, 0.65, 0.7);

		[Caption ("Strength")]
		[MinimumValue (0), MaximumValue (100)]
		public int Strength { get; set; } = 100;
	}
}
