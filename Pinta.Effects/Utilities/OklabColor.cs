using System;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Converts colors to the Oklab color space, in which equal distances look equally different.
/// The formulas are from https://bottosson.github.io/posts/oklab/ (public domain).
/// </summary>
internal static class OklabColor
{
	private static readonly ImmutableArray<float> linear_values = [.. Enumerable.Range (0, 256).Select (i => (float) SrgbUtility.ToLinear ((byte) i))];

	/// <param name="color">A color with straight alpha</param>
	/// <returns>The lightness (0 to 1), the position between green and red, and the position between blue and yellow</returns>
	public static Vector3 FromStraight (ColorBgra color)
	{
		float r = linear_values[color.R];
		float g = linear_values[color.G];
		float b = linear_values[color.B];

		float l = MathF.Cbrt (0.4122214708f * r + 0.5363325363f * g + 0.0514459929f * b);
		float m = MathF.Cbrt (0.2119034982f * r + 0.6806995451f * g + 0.1073969566f * b);
		float s = MathF.Cbrt (0.0883024619f * r + 0.2817188376f * g + 0.6299787005f * b);

		return new (
			0.2104542553f * l + 0.7936177850f * m - 0.0040720468f * s,
			1.9779984951f * l - 2.4285922050f * m + 0.4505937099f * s,
			0.0259040371f * l + 0.7827717662f * m - 0.8086757660f * s);
	}

	/// <returns>A color with straight alpha</returns>
	public static ColorBgra ToStraight (Vector3 color, byte alpha)
	{
		float l = Cube (color.X + 0.3963377774f * color.Y + 0.2158037573f * color.Z);
		float m = Cube (color.X - 0.1055613458f * color.Y - 0.0638541728f * color.Z);
		float s = Cube (color.X - 0.0894841775f * color.Y - 1.2914855480f * color.Z);

		return ColorBgra.FromBgra (
			ToByte (-0.0041960863f * l - 0.7034186147f * m + 1.7076147010f * s),
			ToByte (-1.2684380046f * l + 2.6097574011f * m - 0.3413193965f * s),
			ToByte (4.0767416621f * l - 3.3077115913f * m + 0.2309699292f * s),
			alpha);

		static float Cube (float value) => value * value * value;
		static byte ToByte (float value) => (byte) (255 * SrgbUtility.ToSrgbClamped (value) + 0.5);
	}
}
