using System;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Changes the colors in a part of the color wheel, or gives the whole image the same hue.
/// </summary>
public sealed class HueSaturationPlusEffect (IServiceProvider services) : OptionsEffect<HueSaturationPlusEffect.HueSaturationPlusData> (services)
{
	public override string Icon => Resources.Icons.AdjustmentsHueSaturationPlus;

	public override string Name => Translations.GetString ("Hue / Saturation Plus");

	protected override void Render (ReadOnlySpan<ColorBgra> source, Span<ColorBgra> destination)
	{
		// The distance between two neighboring color ranges
		const float RANGE = 60;

		HueSaturationPlusData data = Data;
		float? center = data.Range == ColorRange.All ? null : ((int) data.Range - 1) * RANGE;
		float saturation = 1 + data.Saturation / 100f;
		float lightness = data.Lightness / 100f;
		float softness = RANGE / 2;

		for (int i = 0; i < source.Length; i++) {

			ColorBgra color = source[i].ToStraightAlpha ();
			HslColor hsl = HslColor.FromStraight (color);

			// The neighboring ranges overlap, so that there are no visible borders.
			float share = center is float hue
				? Math.Clamp (1 - (HslColor.GetHueDistance (hsl.Hue, hue) - data.Width / 2f) / softness, 0, 1)
				: 1;

			if (share == 0) {
				destination[i] = source[i];
				continue;
			}

			HslColor changed = data.Colorize
				? new (HslColor.NormalizeHue (data.Hue), Math.Clamp (saturation / 2, 0, 1), hsl.Lightness)
				: new (HslColor.NormalizeHue (hsl.Hue + data.Hue), Math.Clamp (hsl.Saturation * saturation, 0, 1), hsl.Lightness);

			changed = changed with {
				Lightness = lightness >= 0
					? changed.Lightness + (1 - changed.Lightness) * lightness
					: changed.Lightness * (1 + lightness),
			};

			destination[i] = ColorBgra.Lerp (source[i], changed.ToStraight (color.A).ToPremultipliedAlpha (), share);
		}
	}

	public enum ColorRange
	{
		[Caption ("All Colors")]
		All,

		Reds,
		Yellows,
		Greens,
		Cyans,
		Blues,
		Magentas,
	}

	public sealed class HueSaturationPlusData : EffectData
	{
		[Caption ("Colors")]
		public ColorRange Range { get; set; } = ColorRange.All;

		[Caption ("Width of the Color Range")]
		[MinimumValue (0), MaximumValue (180)]
		public int Width { get; set; } = 45;

		[Caption ("Hue")]
		[MinimumValue (-180), MaximumValue (180)]
		public int Hue { get; set; } = 0;

		[Caption ("Saturation")]
		[MinimumValue (-100), MaximumValue (200)]
		public int Saturation { get; set; } = 0;

		[Caption ("Lightness")]
		[MinimumValue (-100), MaximumValue (100)]
		public int Lightness { get; set; } = 0;

		[Caption ("Colorize")]
		public bool Colorize { get; set; } = false;
	}
}
