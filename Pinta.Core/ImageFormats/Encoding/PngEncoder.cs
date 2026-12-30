using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Pinta.Core;

/// <summary>
/// Creates files with the Portable Network Graphics format (https://www.w3.org/TR/png-3/).
/// </summary>
internal sealed class PngEncoder
{
	private const byte COLOR_TYPE_RGB = 2;
	private const byte COLOR_TYPE_INDEXED = 3;
	private const byte COLOR_TYPE_RGBA = 6;

	/// <summary>
	/// Large images are compressed in parts, so a second copy of all pixels isn't needed.
	/// </summary>
	private const int ROWS_PER_PART = 256;

	private static readonly byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

	/// <summary>
	/// The seven images of an interlaced file: the first pixel and the distance between pixels.
	/// </summary>
	private static readonly (int X, int Y, int StepX, int StepY)[] interlace_passes = [
		(0, 0, 8, 8),
		(4, 0, 8, 8),
		(0, 4, 4, 8),
		(2, 0, 4, 4),
		(0, 2, 2, 4),
		(1, 0, 2, 2),
		(0, 1, 1, 2),
	];

	private static readonly uint[] crc_table = CreateCrcTable ();

	private readonly Size size;
	private readonly byte color_type;
	private readonly int bits_per_pixel;
	private readonly IndexedImage? indexed_image;
	private readonly ColorBgra[] pixels;

	private PngEncoder (Size size, byte colorType, int bitsPerPixel, IndexedImage? indexedImage, ColorBgra[] pixels)
	{
		this.size = size;
		color_type = colorType;
		bits_per_pixel = bitsPerPixel;
		indexed_image = indexedImage;
		this.pixels = pixels;
	}

	/// <param name="pixels">Colors with straight alpha</param>
	/// <param name="hasAlpha">Whether the alpha values are saved</param>
	public static byte[] Encode (ColorBgra[] pixels, Size size, bool hasAlpha, bool isInterlaced, CancellationToken cancellation)
		=> new PngEncoder (
			size,
			hasAlpha ? COLOR_TYPE_RGBA : COLOR_TYPE_RGB,
			hasAlpha ? 32 : 24,
			null,
			pixels
		).Encode (isInterlaced, cancellation);

	/// <param name="bitDepth">1, 2, 4, or 8</param>
	public static byte[] Encode (IndexedImage image, int bitDepth, bool isInterlaced, CancellationToken cancellation)
		=> new PngEncoder (
			image.Size,
			COLOR_TYPE_INDEXED,
			bitDepth,
			image,
			[]
		).Encode (isInterlaced, cancellation);

	private byte[] Encode (bool isInterlaced, CancellationToken cancellation)
	{
		using MemoryStream output = new ();
		output.Write (signature);

		byte[] header = new byte[13];
		BinaryPrimitives.WriteInt32BigEndian (header.AsSpan (0), size.Width);
		BinaryPrimitives.WriteInt32BigEndian (header.AsSpan (4), size.Height);
		header[8] = (byte) (color_type == COLOR_TYPE_INDEXED ? bits_per_pixel : 8);
		header[9] = color_type;
		header[12] = (byte) (isInterlaced ? 1 : 0);
		WriteChunk (output, "IHDR", header);

		if (indexed_image is not null) {

			WriteChunk (output, "PLTE", [.. indexed_image.Palette.SelectMany (color => new[] { color.R, color.G, color.B })]);

			// The colors after the last translucent color can be omitted.
			byte[] alphas = [.. indexed_image.Palette.Select (color => color.A)];
			int count = Array.FindLastIndex (alphas, alpha => alpha != 255) + 1;

			if (count > 0)
				WriteChunk (output, "tRNS", alphas.AsSpan (0, count));
		}

		using MemoryStream compressed = new ();

		using (ZLibStream compressor = new (compressed, CompressionLevel.Optimal, leaveOpen: true)) {
			if (isInterlaced) {
				foreach (var (x, y, stepX, stepY) in interlace_passes)
					WriteRows (compressor, x, y, stepX, stepY, cancellation);
			} else {
				WriteRows (compressor, 0, 0, 1, 1, cancellation);
			}
		}

		WriteChunk (output, "IDAT", compressed.GetBuffer ().AsSpan (0, (int) compressed.Length));
		WriteChunk (output, "IEND", []);

		return output.ToArray ();
	}

	private void WriteRows (Stream output, int startX, int startY, int stepX, int stepY, CancellationToken cancellation)
	{
		int width = (size.Width - startX + stepX - 1) / stepX;
		int height = (size.Height - startY + stepY - 1) / stepY;

		if (width <= 0 || height <= 0)
			return;

		int rowLength = (width * bits_per_pixel + 7) / 8;
		byte[] part = new byte[Math.Min (height, ROWS_PER_PART) * (rowLength + 1)];

		for (int firstRow = 0; firstRow < height; firstRow += ROWS_PER_PART) {

			cancellation.ThrowIfCancellationRequested ();

			int rows = Math.Min (ROWS_PER_PART, height - firstRow);

			Parallel.For (
				0,
				rows,
				() => new byte[3 * rowLength],
				(index, _, buffer) => {

					int row = firstRow + index;
					Span<byte> current = buffer.AsSpan (0, rowLength);
					Span<byte> previous = buffer.AsSpan (rowLength, rowLength);
					Span<byte> filtered = buffer.AsSpan (2 * rowLength, rowLength);

					CopyRow (startX, startY + row * stepY, stepX, current);

					if (row > 0)
						CopyRow (startX, startY + (row - 1) * stepY, stepX, previous);
					else
						previous.Clear ();

					FilterRow (current, previous, filtered, part.AsSpan (index * (rowLength + 1), rowLength + 1));

					return buffer;
				},
				_ => { });

			output.Write (part, 0, rows * (rowLength + 1));
		}
	}

	/// <summary>
	/// Copies the pixels of a row in the arrangement of the file.
	/// </summary>
	private void CopyRow (int startX, int y, int stepX, Span<byte> destination)
	{
		int offset = y * size.Width;

		if (indexed_image is not null) {

			ReadOnlySpan<byte> indices = indexed_image.Indices.AsSpan (offset, size.Width);
			destination.Clear ();

			for (int x = startX, bit = 0; x < indices.Length; x += stepX, bit += bits_per_pixel)
				destination[bit / 8] |= (byte) (indices[x] << (8 - bits_per_pixel - bit % 8));

			return;
		}

		ReadOnlySpan<ColorBgra> row = pixels.AsSpan (offset, size.Width);
		int position = 0;

		for (int x = startX; x < row.Length; x += stepX) {

			ColorBgra color = row[x];
			destination[position++] = color.R;
			destination[position++] = color.G;
			destination[position++] = color.B;

			if (color_type == COLOR_TYPE_RGBA)
				destination[position++] = color.A;
		}
	}

	/// <summary>
	/// Replaces the bytes by differences to their neighbors, which can be compressed better.
	/// The best of the five filters is the one with the smallest sum of differences.
	/// </summary>
	private void FilterRow (ReadOnlySpan<byte> current, ReadOnlySpan<byte> previous, Span<byte> filtered, Span<byte> destination)
	{
		// The position in the palette isn't a brightness, so differences would have no advantage.
		if (color_type == COLOR_TYPE_INDEXED) {
			destination[0] = 0;
			current.CopyTo (destination[1..]);
			return;
		}

		long smallestSum = long.MaxValue;

		for (byte filter = 0; filter < 5; filter++) {

			ApplyFilter (filter, current, previous, filtered);

			long sum = 0;
			foreach (byte value in filtered)
				sum += Math.Abs ((int) (sbyte) value);

			if (sum >= smallestSum)
				continue;

			smallestSum = sum;
			destination[0] = filter;
			filtered.CopyTo (destination[1..]);
		}
	}

	private void ApplyFilter (byte filter, ReadOnlySpan<byte> current, ReadOnlySpan<byte> previous, Span<byte> result)
	{
		int pixelLength = bits_per_pixel / 8;

		for (int i = 0; i < current.Length; i++) {

			int left = i >= pixelLength ? current[i - pixelLength] : 0;
			int up = previous[i];
			int upLeft = i >= pixelLength ? previous[i - pixelLength] : 0;

			int prediction = filter switch {
				1 => left,
				2 => up,
				3 => (left + up) / 2,
				4 => PredictPaeth (left, up, upLeft),
				_ => 0,
			};

			result[i] = (byte) (current[i] - prediction);
		}
	}

	private static int PredictPaeth (int left, int up, int upLeft)
	{
		int prediction = left + up - upLeft;
		int distanceLeft = Math.Abs (prediction - left);
		int distanceUp = Math.Abs (prediction - up);
		int distanceUpLeft = Math.Abs (prediction - upLeft);

		if (distanceLeft <= distanceUp && distanceLeft <= distanceUpLeft)
			return left;

		return distanceUp <= distanceUpLeft ? up : upLeft;
	}

	private static void WriteChunk (Stream output, string type, ReadOnlySpan<byte> data)
	{
		Span<byte> number = stackalloc byte[4];
		byte[] typeBytes = System.Text.Encoding.ASCII.GetBytes (type);

		BinaryPrimitives.WriteInt32BigEndian (number, data.Length);
		output.Write (number);
		output.Write (typeBytes);
		output.Write (data);

		uint crc = UpdateCrc (UpdateCrc (uint.MaxValue, typeBytes), data) ^ uint.MaxValue;
		BinaryPrimitives.WriteUInt32BigEndian (number, crc);
		output.Write (number);
	}

	private static uint[] CreateCrcTable ()
	{
		uint[] result = new uint[256];

		for (uint i = 0; i < result.Length; i++) {
			uint value = i;
			for (int bit = 0; bit < 8; bit++)
				value = (value & 1) != 0 ? 0xEDB88320 ^ value >> 1 : value >> 1;
			result[i] = value;
		}

		return result;
	}

	private static uint UpdateCrc (uint crc, ReadOnlySpan<byte> data)
	{
		foreach (byte value in data)
			crc = crc_table[(crc ^ value) & 0xFF] ^ crc >> 8;

		return crc;
	}
}
