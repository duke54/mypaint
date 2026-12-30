using System;
using System.IO;
using Cairo;

namespace Pinta.Core;

/// <summary>
/// Images are converted to the color space sRGB when they are loaded.
/// The library that decodes image files does this for all formats except for TIFF.
/// </summary>
internal static class TiffColorProfile
{
	private const ushort TAG_COLOR_PROFILE = 34675;

	/// <returns>The color profile, or null if the file has none or isn't a TIFF file</returns>
	public static byte[]? Read (Stream stream)
	{
		try {
			ReadOnlySpan<byte> start = TiffDirectory.ReadBytes (stream, 0, 4);

			return start.SequenceEqual ("II*\0"u8) || start.SequenceEqual ("MM\0*"u8)
				? new TiffDirectory (stream, 0).GetBytes (TAG_COLOR_PROFILE)
				: null;

		} catch (IOException) {
			return null;
		}
	}

	/// <summary>
	/// Converts the colors of an image that has the color profile.
	/// </summary>
	public static void ConvertToSrgb (ImageSurface image, byte[] profile)
	{
		if (!LittleCmsLibrary.IsAvailable)
			return;

		ColorBgra[] pixels = PixelConversion.ToStraightAlpha (image);

		if (!LittleCmsLibrary.ConvertToSrgb (pixels, profile))
			return;

		Span<ColorBgra> destination = image.GetPixelData ();
		for (int i = 0; i < pixels.Length; i++)
			destination[i] = pixels[i].ToPremultipliedAlpha ();

		image.MarkDirty ();
	}
}
