using System;
using System.Linq;
using System.Threading.Tasks;
using Cairo;
using GdkPixbuf;

namespace Pinta.Core;

/// <summary>
/// Image files contain colors with straight alpha, or without alpha.
/// </summary>
internal static class PixelConversion
{
	public static ColorBgra[] ToStraightAlpha (ImageSurface image)
	{
		ColorBgra[] result = image.GetReadOnlyPixelData ().ToArray ();

		Parallel.For (0, image.Height, y => {
			foreach (ref ColorBgra pixel in result.AsSpan (y * image.Width, image.Width))
				if (pixel.A != 255)
					pixel = pixel.ToStraightAlpha ();
		});

		return result;
	}

	/// <returns>The image in front of a white background.</returns>
	public static ColorBgra[] ToOpaque (ImageSurface image)
	{
		ColorBgra[] result = image.GetReadOnlyPixelData ().ToArray ();

		Parallel.For (0, image.Height, y => {
			foreach (ref ColorBgra pixel in result.AsSpan (y * image.Width, image.Width)) {

				int white = 255 - pixel.A;

				if (white != 0)
					pixel = ColorBgra.FromBgra (
						b: (byte) Math.Min (255, pixel.B + white),
						g: (byte) Math.Min (255, pixel.G + white),
						r: (byte) Math.Min (255, pixel.R + white),
						a: 255);
			}
		});

		return result;
	}

	public static bool IsOpaque (ImageSurface image)
	{
		foreach (ColorBgra pixel in image.GetReadOnlyPixelData ())
			if (pixel.A != 255)
				return false;

		return true;
	}

	/// <returns>The image in front of a white background, without an alpha channel.</returns>
	public static Pixbuf ToOpaquePixbuf (ImageSurface image)
	{
		int rowLength = 3 * image.Width;
		byte[] data = new byte[rowLength * image.Height];
		int position = 0;

		foreach (ColorBgra pixel in ToOpaque (image)) {
			data[position++] = pixel.R;
			data[position++] = pixel.G;
			data[position++] = pixel.B;
		}

		using GLib.Bytes bytes = GLib.Bytes.New (data);

		return Pixbuf.NewFromBytes (
			bytes,
			Colorspace.Rgb,
			hasAlpha: false,
			bitsPerSample: 8,
			image.Width,
			image.Height,
			rowLength);
	}

	/// <summary>
	/// Loads the pixels from the data of an image file.
	/// </summary>
	/// <returns>Colors with premultiplied alpha</returns>
	public static ColorBgra[] DecodePixels (byte[] file)
	{
		using GLib.Bytes bytes = GLib.Bytes.New (file);
		using Gio.MemoryInputStream stream = Gio.MemoryInputStream.NewFromBytes (bytes);
		using Pixbuf pixbuf = Pixbuf.NewFromStream (stream, cancellable: null)!; // NRT: only nullable when an error is thrown

		int channels = pixbuf.NChannels;
		ColorBgra[] result = new ColorBgra[pixbuf.Width * pixbuf.Height];
		ReadOnlySpan<byte> data = pixbuf.ReadPixelBytes ().GetRegionSpan<byte> (0, (nuint) (pixbuf.Rowstride * (pixbuf.Height - 1) + channels * pixbuf.Width));

		for (int y = 0; y < pixbuf.Height; y++) {
			for (int x = 0; x < pixbuf.Width; x++) {
				ReadOnlySpan<byte> pixel = data.Slice (y * pixbuf.Rowstride + x * channels, channels);
				byte alpha = channels == 4 ? pixel[3] : (byte) 255;
				result[y * pixbuf.Width + x] = ColorBgra.FromBgra (pixel[2], pixel[1], pixel[0], alpha).ToPremultipliedAlpha ();
			}
		}

		return result;
	}

	/// <param name="isPremultiplied">Whether the colors stay multiplied by alpha</param>
	/// <returns>The bytes of the pixels in the order red, green, blue, alpha</returns>
	public static byte[] ToRgba (ImageSurface image, bool isPremultiplied = false)
	{
		byte[] result = new byte[image.Width * image.Height * 4];

		ReadOnlySpan<ColorBgra> pixels = isPremultiplied ? image.GetReadOnlyPixelData () : ToStraightAlpha (image);
		for (int i = 0; i < pixels.Length; i++) {
			result[4 * i] = pixels[i].R;
			result[4 * i + 1] = pixels[i].G;
			result[4 * i + 2] = pixels[i].B;
			result[4 * i + 3] = pixels[i].A;
		}

		return result;
	}

	/// <returns>The bytes of the pixels in the order red, green, blue. Transparent parts are white.</returns>
	public static byte[] ToRgb (ImageSurface image)
	{
		byte[] result = new byte[image.Width * image.Height * 3];

		ColorBgra[] pixels = ToOpaque (image);
		for (int i = 0; i < pixels.Length; i++) {
			result[3 * i] = pixels[i].R;
			result[3 * i + 1] = pixels[i].G;
			result[3 * i + 2] = pixels[i].B;
		}

		return result;
	}

	/// <returns>The colors of an indexed image, with premultiplied alpha.</returns>
	public static ColorBgra[] CreatePreview (IndexedImage image)
	{
		ColorBgra[] colors = [.. image.Palette.Select (color => color.ToPremultipliedAlpha ())];
		return [.. image.Indices.Select (index => colors[index])];
	}
}
