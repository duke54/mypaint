using System;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using Cairo;

namespace Pinta.Core;

/// <summary>
/// Calculates a short value for the visible pixels of an image. Two images have the same value if they show the same
/// at any position, also if the size of the images is different.
/// </summary>
/// <remarks>
/// The values are stored in image files, so the calculation must not be changed.
/// </remarks>
internal static class PixelFingerprint
{
	private const ulong FACTOR_1 = 0x9E3779B185EBCA87;
	private const ulong FACTOR_2 = 0xC2B2AE3D27D4EB4F;
	private const ulong FACTOR_3 = 0x165667B19E3779F9;

	/// <returns>The smallest area with all visible pixels, and their value. This is null if there are no visible pixels.</returns>
	public static (RectangleI Area, string Value)? Calculate (ImageSurface image)
	{
		int width = image.Width;
		image.Flush ();
		ReadOnlySpan<int> pixels = MemoryMarshal.Cast<ColorBgra, int> (image.GetReadOnlyPixelData ());

		if (Utility.FindBounds (pixels, width, new RectangleI (0, 0, width, image.Height), background: 0) is not RectangleI area)
			return null;

		ulong value = Combine (Combine (FACTOR_3, (ulong) area.Width), (ulong) area.Height);

		for (int y = area.Top; y <= area.Bottom; y++) {

			ReadOnlySpan<int> row = pixels.Slice (y * width + area.Left, area.Width);

			// Two pixels at once are faster.
			foreach (ulong pair in MemoryMarshal.Cast<int, ulong> (row))
				value = Combine (value, pair);

			if (row.Length % 2 != 0)
				value = Combine (value, (uint) row[^1]);
		}

		// Every bit has to influence all other ones.
		value = (value ^ value >> 33) * FACTOR_2;
		value = (value ^ value >> 29) * FACTOR_3;
		value ^= value >> 32;

		return (area, value.ToString ("x16", CultureInfo.InvariantCulture));
	}

	private static ulong Combine (ulong value, ulong next)
		=> BitOperations.RotateLeft (value ^ next * FACTOR_2, 31) * FACTOR_1;
}
