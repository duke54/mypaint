using System;
using GdkPixbuf;

namespace Pinta.Core;

/// <summary>
/// Some file formats contain a small version of the image.
/// </summary>
internal static class Thumbnail
{
	private const int MAXIMUM_SIZE = 256;

	/// <returns>The content of a PNG file</returns>
	public static byte[] Create (Pixbuf image)
	{
		double scale = Math.Min (1, MAXIMUM_SIZE / (double) Math.Max (image.Width, image.Height));

		using Pixbuf thumbnail = image.ScaleSimple (
			Math.Max (1, (int) (image.Width * scale)),
			Math.Max (1, (int) (image.Height * scale)),
			InterpType.Bilinear)!;

		return thumbnail.SaveToBuffer ("png");
	}
}
