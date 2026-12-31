using System;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// A color without transparency.
/// </summary>
/// <param name="Hue">From 0 to 360 (exclusive)</param>
/// <param name="Saturation">From 0 to 1</param>
/// <param name="Lightness">From 0 (black) to 1 (white)</param>
internal readonly record struct HslColor (float Hue, float Saturation, float Lightness)
{
	/// <param name="color">A color with straight alpha</param>
	public static HslColor FromStraight (ColorBgra color)
	{
		int maximum = Math.Max (color.R, Math.Max (color.G, color.B));
		int minimum = Math.Min (color.R, Math.Min (color.G, color.B));
		int range = maximum - minimum;
		float lightness = (maximum + minimum) / 510f;

		if (range == 0)
			return new (0, 0, lightness);

		float hue =
			maximum == color.R ? (color.G - color.B) / (float) range :
			maximum == color.G ? (color.B - color.R) / (float) range + 2 :
			(color.R - color.G) / (float) range + 4;

		return new (
			hue < 0 ? hue * 60 + 360 : hue * 60,
			range / (255 * (1 - Math.Abs (2 * lightness - 1))),
			lightness);
	}

	/// <returns>A color with straight alpha</returns>
	public ColorBgra ToStraight (byte alpha)
	{
		float chroma = (1 - Math.Abs (2 * Lightness - 1)) * Saturation;
		float minimum = Lightness - chroma / 2;
		float hue = Hue;

		return ColorBgra.FromBgraClamped (GetChannel (240), GetChannel (120), GetChannel (0), alpha);

		// The channel is highest at its own hue, and lowest at the opposite side of the color wheel.
		float GetChannel (float channelHue)
		{
			float distance = GetHueDistance (hue, channelHue) / 60;
			return 255 * (minimum + chroma * Math.Clamp (2 - distance, 0, 1)) + 0.5f;
		}
	}

	/// <returns>The distance on the color wheel, from 0 to 180</returns>
	public static float GetHueDistance (float a, float b)
	{
		float distance = Math.Abs (a - b) % 360;
		return distance > 180 ? 360 - distance : distance;
	}

	/// <returns>The same position on the color wheel, from 0 to 360 (exclusive)</returns>
	public static float NormalizeHue (float hue)
	{
		float result = hue % 360;
		return result < 0 ? result + 360 : result;
	}
}
