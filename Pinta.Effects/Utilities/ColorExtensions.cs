using Pinta.Core;

namespace Pinta.Effects;

internal static class ColorExtensions
{
	/// <summary>
	/// Multiplies all channels of a color with premultiplied alpha, so that it gets more transparent.
	/// </summary>
	/// <param name="opacity">255 returns the same color.</param>
	public static ColorBgra WithOpacity (this ColorBgra color, byte opacity)
		=> ColorBgra.FromBgra (
			Multiply (color.B, opacity),
			Multiply (color.G, opacity),
			Multiply (color.R, opacity),
			Multiply (color.A, opacity));

	/// <param name="opacity">1 returns the same color.</param>
	public static ColorBgra WithOpacity (this ColorBgra color, float opacity)
		=> color.WithOpacity ((byte) (255 * opacity + 0.5f));

	/// <summary>
	/// Draws a color with premultiplied alpha on top of another one.
	/// </summary>
	public static ColorBgra DrawnOn (this ColorBgra top, ColorBgra bottom)
	{
		byte remaining = (byte) (255 - top.A);
		return ColorBgra.FromBgra (
			(byte) (top.B + Multiply (bottom.B, remaining)),
			(byte) (top.G + Multiply (bottom.G, remaining)),
			(byte) (top.R + Multiply (bottom.R, remaining)),
			(byte) (top.A + Multiply (bottom.A, remaining)));
	}

	/// <returns>The rounded product of two fractions of 255</returns>
	private static byte Multiply (byte a, byte b)
	{
		int product = a * b + 128;
		return (byte) ((product + (product >> 8)) >> 8);
	}
}
