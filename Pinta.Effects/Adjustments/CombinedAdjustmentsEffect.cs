using System;
using System.Collections.Immutable;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Contains the most common adjustments for photos, so that they can be compared in a single dialog.
/// </summary>
public sealed class CombinedAdjustmentsEffect (IServiceProvider services) : OptionsEffect<CombinedAdjustmentsEffect.CombinedAdjustmentsData> (services)
{
	public override string Icon => Resources.Icons.AdjustmentsCombined;

	public override string Name => Translations.GetString ("Combined Adjustments");

	/// <summary>
	/// The changes that affect each channel separately, for every value of a channel.
	/// </summary>
	private sealed record Tables (ImmutableArray<float> Blue, ImmutableArray<float> Green, ImmutableArray<float> Red);

	private Tables CreateTables ()
	{
		CombinedAdjustmentsData data = Data;

		// Warm colors contain more red light and less blue light.
		double warmth = data.Temperature / 100d * 0.5;
		double magenta = data.Tint / 100d * 0.3;

		return new (CreateTable (1 - warmth), CreateTable (1 - magenta), CreateTable (1 + warmth));

		ImmutableArray<float> CreateTable (double gain)
		{
			double light = gain * Math.Pow (2, data.Exposure);
			double contrast = data.Contrast >= 0 ? 1 + data.Contrast / 50d : 1 + data.Contrast / 100d;

			var result = ImmutableArray.CreateBuilder<float> (256);
			for (int i = 0; i < 256; i++) {
				double value = SrgbUtility.ToSrgbClamped (SrgbUtility.ToLinear ((byte) i) * light);
				value = Math.Pow (value, 1 / data.Gamma);

				// Each of these curves has its maximum in the dark or in the bright half, and is 0 at both ends.
				double dark = value * Math.Pow (1 - value, 3) * 4;
				double bright = Math.Pow (value, 3) * (1 - value) * 4;
				value += data.Shadows / 100d * dark + data.Highlights / 100d * bright;

				value = (value - 0.5) * contrast + 0.5 + data.Brightness / 200d;
				result.Add ((float) Math.Clamp (value, 0, 1));
			}
			return result.MoveToImmutable ();
		}
	}

	protected override void Render (ReadOnlySpan<ColorBgra> source, Span<ColorBgra> destination)
	{
		// The share of each channel in the perceived brightness
		const float RED = 0.299f;
		const float GREEN = 0.587f;
		const float BLUE = 0.114f;

		Tables tables = GetRenderData (CreateTables);
		ReadOnlySpan<float> blueTable = tables.Blue.AsSpan ();
		ReadOnlySpan<float> greenTable = tables.Green.AsSpan ();
		ReadOnlySpan<float> redTable = tables.Red.AsSpan ();

		float saturation = 1 + Data.Saturation / 100f;
		float vibrance = Data.Vibrance / 100f;
		(float sin, float cos) = MathF.SinCos (Data.Hue * MathF.PI / 180);
		bool changesColors = Data.Saturation != 0 || Data.Vibrance != 0 || Data.Hue != 0;

		for (int i = 0; i < source.Length; i++) {

			ColorBgra color = source[i].ToStraightAlpha ();
			float blue = blueTable[color.B];
			float green = greenTable[color.G];
			float red = redTable[color.R];

			if (changesColors) {
				float luma = RED * red + GREEN * green + BLUE * blue;

				// Vibrance has the largest effect on colors that are not saturated yet.
				float range = Math.Max (red, Math.Max (green, blue)) - Math.Min (red, Math.Min (green, blue));
				float factor = Math.Max (0, saturation * (1 + vibrance * (1 - range)));

				// These are the two components of the color in the YUV color space. The hue is their direction.
				float u = (blue - luma) * factor;
				float v = (red - luma) * factor;
				const float SCALE = 0.492f / 0.877f;
				float rotatedU = u * cos - v / SCALE * sin;
				float rotatedV = v * cos + u * SCALE * sin;

				blue = luma + rotatedU;
				red = luma + rotatedV;
				green = luma - (RED * rotatedV + BLUE * rotatedU) / GREEN;
			}

			destination[i] = ColorBgra.FromBgraClamped (
				255 * blue + 0.5f,
				255 * green + 0.5f,
				255 * red + 0.5f,
				color.A).ToPremultipliedAlpha ();
		}
	}

	public sealed class CombinedAdjustmentsData : EffectData
	{
		[Caption ("Exposure")]
		[MinimumValue (-3), MaximumValue (3)]
		public double Exposure { get; set; } = 0;

		[Caption ("Brightness")]
		[MinimumValue (-100), MaximumValue (100)]
		public int Brightness { get; set; } = 0;

		[Caption ("Contrast")]
		[MinimumValue (-100), MaximumValue (100)]
		public int Contrast { get; set; } = 0;

		[Caption ("Gamma")]
		[MinimumValue (0), MaximumValue (4)]
		public double Gamma {
			get => gamma;
			set => gamma = Math.Max (MINIMUM_GAMMA, value);
		}

		private const double MINIMUM_GAMMA = 0.1;
		private double gamma = 1;

		[Caption ("Shadows")]
		[MinimumValue (-100), MaximumValue (100)]
		public int Shadows { get; set; } = 0;

		[Caption ("Highlights")]
		[MinimumValue (-100), MaximumValue (100)]
		public int Highlights { get; set; } = 0;

		[Caption ("Temperature")]
		[MinimumValue (-100), MaximumValue (100)]
		public int Temperature { get; set; } = 0;

		[Caption ("Tint")]
		[MinimumValue (-100), MaximumValue (100)]
		public int Tint { get; set; } = 0;

		[Caption ("Saturation")]
		[MinimumValue (-100), MaximumValue (200)]
		public int Saturation { get; set; } = 0;

		[Caption ("Vibrance")]
		[MinimumValue (-100), MaximumValue (100)]
		public int Vibrance { get; set; } = 0;

		[Caption ("Hue")]
		[MinimumValue (-180), MaximumValue (180)]
		public int Hue { get; set; } = 0;
	}
}
