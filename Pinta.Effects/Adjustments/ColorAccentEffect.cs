using System;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Keeps the pixels with a similar hue, and removes the color of all other pixels.
/// </summary>
public sealed class ColorAccentEffect (IServiceProvider services) : OptionsEffect<ColorAccentEffect.ColorAccentData> (services)
{
	public override string Icon => Resources.Icons.AdjustmentsColorAccent;

	public override string Name => Translations.GetString ("Color Accent");

	protected override void Render (ReadOnlySpan<ColorBgra> source, Span<ColorBgra> destination)
	{
		float hue = HslColor.FromStraight (Data.Color.ToColorBgra ().ToStraightAlpha ()).Hue;
		float tolerance = Data.Tolerance;
		float softness = Math.Max (0.01f, Data.Softness);
		float boost = 1 + Data.Boost / 100f;
		float remaining = Data.RemainingColor / 100f;

		for (int i = 0; i < source.Length; i++) {

			ColorBgra color = source[i].ToStraightAlpha ();
			HslColor hsl = HslColor.FromStraight (color);

			float distance = HslColor.GetHueDistance (hsl.Hue, hue);
			float share = Math.Clamp (1 - (distance - tolerance) / softness, 0, 1);

			// This changes the distance from gray, which keeps the perceived brightness.
			float saturation = remaining + share * (boost - remaining);
			float gray = color.GetIntensityByte ();
			destination[i] = ColorBgra.FromBgraClamped (
				gray + (color.B - gray) * saturation + 0.5f,
				gray + (color.G - gray) * saturation + 0.5f,
				gray + (color.R - gray) * saturation + 0.5f,
				color.A).ToPremultipliedAlpha ();
		}
	}

	public sealed class ColorAccentData : EffectData
	{
		[Caption ("Color to Keep")]
		public Cairo.Color Color { get; set; } = Cairo.Color.Red;

		[Caption ("Tolerance")]
		[MinimumValue (0), MaximumValue (180)]
		public int Tolerance { get; set; } = 25;

		[Caption ("Softness")]
		[MinimumValue (0), MaximumValue (90)]
		public int Softness { get; set; } = 15;

		[Caption ("Increase the Saturation of the Kept Color")]
		[MinimumValue (0), MaximumValue (200)]
		public int Boost { get; set; } = 0;

		[Caption ("Saturation of the Other Colors")]
		[MinimumValue (0), MaximumValue (100)]
		public int RemainingColor { get; set; } = 0;
	}
}
