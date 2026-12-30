using System;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;

namespace Pinta.Core;

internal enum DdsCompression
{
	None,
	Bc1,
	Bc2,
	Bc3,

	/// <summary>
	/// BC3 with the red channel in the alpha channel, which is used for normal maps.
	/// </summary>
	Bc3Rxgb,
	Bc4,
	Bc4Signed,
	Bc5,
	Bc5Signed,
	Bc7,
}

/// <summary>
/// The positions of the channels in the number of an uncompressed pixel.
/// </summary>
internal readonly record struct DdsMasks (int BitsPerPixel, uint Red, uint Green, uint Blue, uint Alpha)
{
	/// <summary>
	/// Whether the red channel contains the brightness.
	/// </summary>
	public bool IsGray { get; init; }

	/// <summary>
	/// Whether the channels contain numbers from -127 to 127.
	/// </summary>
	public bool IsSigned { get; init; }
}

/// <summary>
/// One of the ways in which pixels can be stored in a DDS file.
/// </summary>
/// <param name="Label">The name in the list of formats</param>
/// <param name="FourCharacterCode">Identifies compressed formats in the original version of the header</param>
/// <param name="Number">Identifies the format in the extended header (DXGI_FORMAT), or 0 if the original header is used for new files</param>
/// <param name="Masks">Only for uncompressed formats</param>
internal sealed record DdsPixelFormat (string Label, DdsCompression Compression, string? FourCharacterCode, int Number, DdsMasks Masks = default)
{
	/// <summary>
	/// The number of bytes of a compressed block with 4x4 pixels
	/// </summary>
	public int BlockLength
		=> Compression is DdsCompression.Bc1 or DdsCompression.Bc4 or DdsCompression.Bc4Signed ? 8 : 16;

	public int GetRowLength (int width)
		=> Compression == DdsCompression.None
		? (width * Masks.BitsPerPixel + 7) / 8
		: (width + 3) / 4 * BlockLength;

	/// <returns>The number of rows of pixels or blocks</returns>
	public int GetRowCount (int height)
		=> Compression == DdsCompression.None ? height : (height + 3) / 4;

	private static readonly DdsMasks bgra = new (32, 0xFF0000, 0xFF00, 0xFF, 0xFF000000);
	private static readonly DdsMasks bgrx = new (32, 0xFF0000, 0xFF00, 0xFF, 0);
	private static readonly DdsMasks rgba = new (32, 0xFF, 0xFF00, 0xFF0000, 0xFF000000);
	private static readonly DdsMasks rgbx = new (32, 0xFF, 0xFF00, 0xFF0000, 0);
	private static readonly DdsMasks bgr_565 = new (16, 0xF800, 0x7E0, 0x1F, 0);
	private static readonly DdsMasks bgra_5551 = new (16, 0x7C00, 0x3E0, 0x1F, 0x8000);
	private static readonly DdsMasks bgra_4444 = new (16, 0xF00, 0xF0, 0xF, 0xF000);
	private static readonly DdsMasks gray = new (8, 0xFF, 0xFF, 0xFF, 0) { IsGray = true };
	private static readonly DdsMasks gray_with_alpha = new (16, 0xFF, 0xFF, 0xFF, 0xFF00) { IsGray = true };
	private static readonly DdsMasks rg = new (16, 0xFF, 0xFF00, 0, 0);

	/// <summary>
	/// The formats for new files. Their positions are stored in the settings.
	/// </summary>
	public static ImmutableArray<DdsPixelFormat> All { get; } = [
		new ("BC1 (Linear, DXT1)", DdsCompression.Bc1, "DXT1", 0),
		new ("BC1 (sRGB, DX 10+)", DdsCompression.Bc1, null, 72),
		new ("BC2 (Linear, DXT3)", DdsCompression.Bc2, "DXT3", 0),
		new ("BC2 (sRGB, DX 10+)", DdsCompression.Bc2, null, 75),
		new ("BC3 (Linear, DXT5)", DdsCompression.Bc3, "DXT5", 0),
		new ("BC3 (sRGB, DX 10+)", DdsCompression.Bc3, null, 78),
		new ("BC3 (Linear, RXGB)", DdsCompression.Bc3Rxgb, "RXGB", 0),
		new ("BC4 (Linear, Unsigned)", DdsCompression.Bc4, "BC4U", 0),
		new ("BC4 (Linear, Unsigned, ATI1)", DdsCompression.Bc4, "ATI1", 0),
		new ("BC5 (Linear, Unsigned)", DdsCompression.Bc5, "BC5U", 0),
		new ("BC5 (Linear, Unsigned, ATI2)", DdsCompression.Bc5, "ATI2", 0),
		new ("BC5 (Linear, Signed)", DdsCompression.Bc5Signed, "BC5S", 0),
		new ("BC7 (Linear, DX 11+)", DdsCompression.Bc7, null, 98),
		new ("BC7 (sRGB, DX 11+)", DdsCompression.Bc7, null, 99),
		new ("B8G8R8A8 (Linear, A8R8G8B8)", DdsCompression.None, null, 0, bgra),
		new ("B8G8R8A8 (sRGB, DX 10+)", DdsCompression.None, null, 91, bgra),
		new ("B8G8R8X8 (Linear, X8R8G8B8)", DdsCompression.None, null, 0, bgrx),
		new ("B8G8R8X8 (sRGB, DX 10+)", DdsCompression.None, null, 93, bgrx),
		new ("R8G8B8A8 (Linear, A8B8G8R8)", DdsCompression.None, null, 0, rgba),
		new ("R8G8B8A8 (sRGB, DX 10+)", DdsCompression.None, null, 29, rgba),
		new ("R8G8B8X8 (Linear, X8B8G8R8)", DdsCompression.None, null, 0, rgbx),
		new ("B8G8R8 (Linear, R8G8B8)", DdsCompression.None, null, 0, new (24, 0xFF0000, 0xFF00, 0xFF, 0)),
		new ("B5G5R5A1 (Linear, A1R5G5B5)", DdsCompression.None, null, 0, bgra_5551),
		new ("B4G4R4A4 (Linear, A4R4G4B4)", DdsCompression.None, null, 0, bgra_4444),
		new ("B5G6R5 (Linear, R5G6B5)", DdsCompression.None, null, 0, bgr_565),
		new ("R8 (Linear, Unsigned, L8)", DdsCompression.None, null, 0, gray),
		new ("R8A8 (Linear, Unsigned, A8L8)", DdsCompression.None, null, 0, gray_with_alpha),
		new ("R8G8 (Linear, Unsigned, DX 10+)", DdsCompression.None, null, 49, rg),
		new ("R8G8 (Linear, Signed, V8U8)", DdsCompression.None, null, 0, rg with { IsSigned = true }),
	];

	/// <returns>The format with the number, or null if it is not supported</returns>
	public static DdsPixelFormat? FromNumber (uint number)
		=> number switch {
			27 or 28 or 29 => Create (DdsCompression.None, rgba),
			48 or 49 => Create (DdsCompression.None, rg),
			51 => Create (DdsCompression.None, rg with { IsSigned = true }),
			60 or 61 => Create (DdsCompression.None, gray),
			65 => Create (DdsCompression.None, new DdsMasks (8, 0, 0, 0, 0xFF)),
			>= 70 and <= 72 => Create (DdsCompression.Bc1),
			>= 73 and <= 75 => Create (DdsCompression.Bc2),
			>= 76 and <= 78 => Create (DdsCompression.Bc3),
			79 or 80 => Create (DdsCompression.Bc4),
			81 => Create (DdsCompression.Bc4Signed),
			82 or 83 => Create (DdsCompression.Bc5),
			84 => Create (DdsCompression.Bc5Signed),
			85 => Create (DdsCompression.None, bgr_565),
			86 => Create (DdsCompression.None, bgra_5551),
			87 or 90 or 91 => Create (DdsCompression.None, bgra),
			88 or 92 or 93 => Create (DdsCompression.None, bgrx),
			>= 97 and <= 99 => Create (DdsCompression.Bc7),
			115 => Create (DdsCompression.None, bgra_4444),
			_ => null,
		};

	/// <returns>The format with the code, or null if it is not supported</returns>
	public static DdsPixelFormat? FromCode (string code)
		=> code switch {
			"DXT2" => Create (DdsCompression.Bc2),
			"DXT4" => Create (DdsCompression.Bc3),
			"BC4S" => Create (DdsCompression.Bc4Signed),
			_ => All.FirstOrDefault (format => format.FourCharacterCode == code),
		};

	public static DdsPixelFormat FromMasks (DdsMasks masks)
		=> Create (DdsCompression.None, masks);

	/// <summary>
	/// Whether it makes a difference if colors are compared as they are visible.
	/// </summary>
	public bool SupportsPerceptualColors
		=> Compression is DdsCompression.Bc1 or DdsCompression.Bc2 or DdsCompression.Bc3;

	/// <summary>
	/// Whether the errors of pixels can be compensated by their neighbors.
	/// </summary>
	public bool SupportsDithering
		=> SupportsPerceptualColors || HasSmallChannels;

	private bool HasSmallChannels
		=> Compression == DdsCompression.None && !Masks.IsGray && GetMaximum (Masks.Green) < 255 && Masks.Green != 0;

	private static uint GetMaximum (uint mask)
		=> mask == 0 ? 0 : mask >> BitOperations.TrailingZeroCount (mask);

	/// <summary>
	/// Replaces the colors by those that an uncompressed format can contain. The errors are distributed
	/// to the next pixels (Floyd-Steinberg). This has no effect on other formats.
	/// </summary>
	/// <param name="pixels">All pixels of the image with straight alpha</param>
	public void DitherPixels (Span<ColorBgra> pixels, Size size)
	{
		if (!HasSmallChannels)
			return;

		Vector3 maximum = new (GetMaximum (Masks.Blue), GetMaximum (Masks.Green), GetMaximum (Masks.Red));

		// The errors have a margin of one pixel at both sides.
		var errors = new Vector3[size.Width + 2];
		var nextErrors = new Vector3[size.Width + 2];

		for (int y = 0; y < size.Height; y++) {

			Span<ColorBgra> row = pixels.Slice (y * size.Width, size.Width);

			for (int x = 0; x < row.Length; x++) {

				ColorBgra pixel = row[x];
				if (pixel.A == 0)
					continue; // The color is invisible.

				Vector3 color = new Vector3 (pixel.B, pixel.G, pixel.R) + errors[x + 1];
				Vector3 number = Vector3.Clamp (
					Vector3.Round (color * maximum / 255),
					Vector3.Zero,
					maximum);
				Vector3 result = Vector3.Round (number * 255 / maximum);
				Vector3 error = color - result;

				row[x] = ColorBgra.FromBgra ((byte) result.X, (byte) result.Y, (byte) result.Z, pixel.A);

				errors[x + 2] += error * (7 / 16f);
				nextErrors[x] += error * (3 / 16f);
				nextErrors[x + 1] += error * (5 / 16f);
				nextErrors[x + 2] += error * (1 / 16f);
			}

			(errors, nextErrors) = (nextErrors, errors);
			Array.Clear (nextErrors);
		}
	}

	private static DdsPixelFormat Create (DdsCompression compression, DdsMasks masks = default)
		=> new (string.Empty, compression, null, 0, masks);

	/// <summary>
	/// Reads a row of pixels, or a row of blocks with four rows of pixels.
	/// </summary>
	/// <param name="pixels">All pixels of the image with straight alpha</param>
	public void DecodeRow (ReadOnlySpan<byte> data, Span<ColorBgra> pixels, Size size, int row)
	{
		if (Compression == DdsCompression.None) {
			DecodeUncompressed (data, pixels.Slice (row * size.Width, size.Width));
			return;
		}

		Span<ColorBgra> block = stackalloc ColorBgra[BlockDecoder.PIXELS_PER_BLOCK];

		for (int x = 0; x < size.Width; x += 4) {

			DecodeBlock (data.Slice (x / 4 * BlockLength, BlockLength), block);

			// The blocks at the edges can be larger than the image.
			int width = Math.Min (4, size.Width - x);
			int height = Math.Min (4, size.Height - 4 * row);

			for (int y = 0; y < height; y++)
				block.Slice (4 * y, width).CopyTo (pixels[((4 * row + y) * size.Width + x)..]);
		}
	}

	private void DecodeBlock (ReadOnlySpan<byte> data, Span<ColorBgra> pixels)
	{
		Span<byte> first = stackalloc byte[BlockDecoder.PIXELS_PER_BLOCK];
		Span<byte> second = stackalloc byte[BlockDecoder.PIXELS_PER_BLOCK];

		switch (Compression) {
			case DdsCompression.Bc1:
				BlockDecoder.DecodeColors (data, pixels, hasFourColors: false);
				break;

			case DdsCompression.Bc2:
			case DdsCompression.Bc3:
			case DdsCompression.Bc3Rxgb:
				if (Compression == DdsCompression.Bc2)
					BlockDecoder.DecodeSmallAlpha (data, first);
				else
					BlockDecoder.DecodeChannel (data, first, isSigned: false);

				BlockDecoder.DecodeColors (data[8..], pixels, hasFourColors: true);

				for (int i = 0; i < pixels.Length; i++)
					pixels[i] = Compression == DdsCompression.Bc3Rxgb
						? ColorBgra.FromBgr (pixels[i].B, pixels[i].G, first[i])
						: ColorBgra.FromBgra (pixels[i].B, pixels[i].G, pixels[i].R, first[i]);
				break;

			case DdsCompression.Bc4:
			case DdsCompression.Bc4Signed:
				BlockDecoder.DecodeChannel (data, first, Compression == DdsCompression.Bc4Signed);
				for (int i = 0; i < pixels.Length; i++)
					pixels[i] = ColorBgra.FromBgr (first[i], first[i], first[i]);
				break;

			case DdsCompression.Bc5:
			case DdsCompression.Bc5Signed:
				BlockDecoder.DecodeChannel (data, first, Compression == DdsCompression.Bc5Signed);
				BlockDecoder.DecodeChannel (data[8..], second, Compression == DdsCompression.Bc5Signed);
				for (int i = 0; i < pixels.Length; i++)
					pixels[i] = ColorBgra.FromBgr (GetMissingChannel (Compression == DdsCompression.Bc5Signed), second[i], first[i]);
				break;

			case DdsCompression.Bc7:
				BlockDecoder.DecodeBc7 (data, pixels);
				break;
		}
	}

	/// <summary>
	/// Channels that aren't contained in the file have the value 0. For signed values, this is the middle of the range.
	/// </summary>
	private static byte GetMissingChannel (bool isSigned)
		=> isSigned ? (byte) 128 : (byte) 0;

	private void DecodeUncompressed (ReadOnlySpan<byte> data, Span<ColorBgra> pixels)
	{
		int length = Masks.BitsPerPixel / 8;

		for (int x = 0; x < pixels.Length; x++) {

			uint value = 0;
			for (int i = 0; i < length; i++)
				value |= (uint) data[x * length + i] << 8 * i;

			byte red = GetChannel (value, Masks.Red);

			pixels[x] = Masks.IsGray
				? ColorBgra.FromBgra (red, red, red, Masks.Alpha == 0 ? (byte) 255 : GetChannel (value, Masks.Alpha))
				: ColorBgra.FromBgra (
					GetChannel (value, Masks.Blue),
					GetChannel (value, Masks.Green),
					red,
					Masks.Alpha == 0 ? (byte) 255 : GetChannel (value, Masks.Alpha));
		}

		byte GetChannel (uint value, uint mask)
		{
			if (mask == 0)
				return GetMissingChannel (Masks.IsSigned);

			int shift = BitOperations.TrailingZeroCount (mask);
			uint maximum = mask >> shift;
			uint channel = (value & mask) >> shift;

			if (Masks.IsSigned)
				return (byte) ((Math.Max (-127, (int) (sbyte) channel) + 127) * 255 / 254.0 + 0.5);

			return (byte) ((channel * 255UL + maximum / 2) / maximum);
		}
	}

	/// <summary>
	/// Writes a row of pixels, or a row of blocks with four rows of pixels.
	/// </summary>
	/// <param name="pixels">All pixels of the image with straight alpha</param>
	public void EncodeRow (ReadOnlySpan<ColorBgra> pixels, Size size, int row, DdsEncodingOptions options, Span<byte> data)
	{
		if (Compression == DdsCompression.None) {
			EncodeUncompressed (pixels.Slice (row * size.Width, size.Width), data);
			return;
		}

		Span<ColorBgra> block = stackalloc ColorBgra[BlockDecoder.PIXELS_PER_BLOCK];

		for (int x = 0; x < size.Width; x += 4) {

			// The last pixels are repeated if the block is larger than the image.
			for (int i = 0; i < block.Length; i++)
				block[i] = pixels[Math.Min (4 * row + i / 4, size.Height - 1) * size.Width + Math.Min (x + i % 4, size.Width - 1)];

			EncodeBlock (block, options, data.Slice (x / 4 * BlockLength, BlockLength));
		}
	}

	private void EncodeBlock (scoped ReadOnlySpan<ColorBgra> pixels, DdsEncodingOptions options, Span<byte> data)
	{
		Span<byte> first = stackalloc byte[BlockDecoder.PIXELS_PER_BLOCK];
		Span<byte> second = stackalloc byte[BlockDecoder.PIXELS_PER_BLOCK];
		Span<bool> opaque = stackalloc bool[BlockDecoder.PIXELS_PER_BLOCK];
		Span<ColorBgra> buffer = stackalloc ColorBgra[BlockDecoder.PIXELS_PER_BLOCK];

		switch (Compression) {
			case DdsCompression.Bc1:
				for (int i = 0; i < pixels.Length; i++)
					opaque[i] = pixels[i].A >= 128;
				BlockEncoder.EncodeColors (pixels, opaque, hasFourColors: false, options, data);
				break;

			case DdsCompression.Bc2:
			case DdsCompression.Bc3:
				for (int i = 0; i < pixels.Length; i++)
					first[i] = pixels[i].A;
				pixels = ReplaceInvisibleColors (pixels, buffer);
				if (Compression == DdsCompression.Bc2)
					BlockEncoder.EncodeSmallAlpha (first, data);
				else
					BlockEncoder.EncodeChannel (first, data, isSigned: false);
				BlockEncoder.EncodeColors (pixels, opaque, hasFourColors: true, options, data[8..]);
				break;

			case DdsCompression.Bc3Rxgb:
				for (int i = 0; i < pixels.Length; i++) {
					first[i] = pixels[i].R;
					buffer[i] = ColorBgra.FromBgr (pixels[i].B, pixels[i].G, 0);
				}
				BlockEncoder.EncodeChannel (first, data, isSigned: false);
				BlockEncoder.EncodeColors (buffer, opaque, hasFourColors: true, default, data[8..]); // These aren't colors.
				break;

			case DdsCompression.Bc4:
				for (int i = 0; i < pixels.Length; i++)
					first[i] = pixels[i].GetIntensityByte ();
				BlockEncoder.EncodeChannel (first, data, isSigned: false);
				break;

			case DdsCompression.Bc5:
			case DdsCompression.Bc5Signed:
				for (int i = 0; i < pixels.Length; i++) {
					first[i] = pixels[i].R;
					second[i] = pixels[i].G;
				}
				BlockEncoder.EncodeChannel (first, data, Compression == DdsCompression.Bc5Signed);
				BlockEncoder.EncodeChannel (second, data[8..], Compression == DdsCompression.Bc5Signed);
				break;

			case DdsCompression.Bc7:
				pixels = ReplaceInvisibleColors (pixels, buffer);
				BlockEncoder.EncodeBc7 (pixels, options.Bc7Partitions, data);
				break;

			default:
				throw new NotSupportedException ();
		}
	}

	/// <summary>
	/// The colors of completely transparent pixels don't matter. The visible colors can be saved more precisely if the others are similar.
	/// </summary>
	private static ReadOnlySpan<ColorBgra> ReplaceInvisibleColors (ReadOnlySpan<ColorBgra> pixels, Span<ColorBgra> buffer)
	{
		int count = 0, red = 0, green = 0, blue = 0;

		foreach (ColorBgra pixel in pixels) {
			if (pixel.A == 0)
				continue;
			count++;
			red += pixel.R;
			green += pixel.G;
			blue += pixel.B;
		}

		if (count == 0 || count == pixels.Length)
			return pixels;

		ColorBgra average = ColorBgra.FromBgra ((byte) (blue / count), (byte) (green / count), (byte) (red / count), 0);

		for (int i = 0; i < pixels.Length; i++)
			buffer[i] = pixels[i].A == 0 ? average : pixels[i];

		return buffer;
	}

	private void EncodeUncompressed (ReadOnlySpan<ColorBgra> pixels, Span<byte> data)
	{
		int length = Masks.BitsPerPixel / 8;

		for (int x = 0; x < pixels.Length; x++) {

			ColorBgra pixel = pixels[x];

			uint value = Masks.IsGray
				? ToChannel (pixel.GetIntensityByte (), Masks.Red) | ToChannel (pixel.A, Masks.Alpha)
				: ToChannel (pixel.R, Masks.Red) | ToChannel (pixel.G, Masks.Green) | ToChannel (pixel.B, Masks.Blue) | ToChannel (pixel.A, Masks.Alpha);

			for (int i = 0; i < length; i++)
				data[x * length + i] = (byte) (value >> 8 * i);
		}

		uint ToChannel (byte value, uint mask)
		{
			if (mask == 0)
				return 0;

			int shift = BitOperations.TrailingZeroCount (mask);

			if (Masks.IsSigned)
				return (uint) (byte) (sbyte) ((value * 254 + 127) / 255 - 127) << shift;

			uint maximum = mask >> shift;
			return (value * maximum + 127) / 255 << shift;
		}
	}
}
