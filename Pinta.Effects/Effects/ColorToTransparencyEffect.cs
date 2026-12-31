using System;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Makes the pixels with a similar color transparent, for example a white background.
/// </summary>
public sealed class ColorToTransparencyEffect (IServiceProvider services) : OptionsEffect<ColorToTransparencyEffect.ColorToTransparencyData> (services)
{
	public override string Icon => Resources.Icons.EffectsColorTransparency;

	public override string Name => Translations.GetString ("Make Color Transparent");

	public override string EffectMenuCategory => Translations.GetString ("Color");

	protected override void Render (ReadOnlySpan<ColorBgra> source, Span<ColorBgra> destination)
	{
		ColorBgra removed = Data.Color.ToColorBgra ().ToStraightAlpha ();
		float tolerance = Data.Tolerance * 2.55f;
		float softness = Math.Max (0.01f, Data.Softness * 2.55f);
		bool clean = Data.CleanEdges;

		for (int i = 0; i < source.Length; i++) {

			ColorBgra color = source[i].ToStraightAlpha ();

			// The largest difference of a channel is also the opacity with which the pixel must be mixed
			// with the removed color to get the original pixel.
			int difference = Math.Max (Math.Abs (color.R - removed.R), Math.Max (Math.Abs (color.G - removed.G), Math.Abs (color.B - removed.B)));
			float opacity = Math.Clamp ((difference - tolerance) / softness, 0, 1);

			if (opacity == 1) {
				destination[i] = source[i];
				continue;
			}

			if (opacity == 0) {
				destination[i] = ColorBgra.Transparent;
				continue;
			}

			// The remaining share of the removed color is subtracted from pixels at the edge.
			float alpha = opacity * color.A;
			ColorBgra remaining = clean
				? ColorBgra.FromBgraClamped (
					Unmix (color.B, removed.B, opacity),
					Unmix (color.G, removed.G, opacity),
					Unmix (color.R, removed.R, opacity),
					alpha + 0.5f)
				: ColorBgra.FromBgra (color.B, color.G, color.R, (byte) (alpha + 0.5f));
			destination[i] = remaining.ToPremultipliedAlpha ();
		}

		static float Unmix (byte mixed, byte removed, float opacity)
			=> (mixed - (1 - opacity) * removed) / opacity + 0.5f;
	}

	public sealed class ColorToTransparencyData : EffectData
	{
		[Caption ("Color")]
		public Cairo.Color Color { get; set; } = Cairo.Color.White;

		[Caption ("Tolerance")]
		[MinimumValue (0), MaximumValue (100)]
		public int Tolerance { get; set; } = 5;

		[Caption ("Softness")]
		[Hint ("With a tolerance of 0 and a softness of 100, each pixel only loses its share of the color.")]
		[MinimumValue (0), MaximumValue (100)]
		public int Softness { get; set; } = 20;

		[Caption ("Remove the Color from Partly Transparent Pixels")]
		public bool CleanEdges { get; set; } = true;
	}
}
