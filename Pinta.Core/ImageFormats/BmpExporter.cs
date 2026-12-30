using System;
using System.Collections.Immutable;
using System.IO;
using System.Threading;
using Cairo;

namespace Pinta.Core;

public sealed class BmpExporter : ConfigurableExporter
{
	internal const string BIT_DEPTH = "bit-depth";
	internal const string DITHERING = "dithering";

	private const int FILE_HEADER_SIZE = 14;
	private const int INFO_HEADER_SIZE = 40;

	/// <summary>
	/// This version of the header is needed for the alpha channel.
	/// </summary>
	private const int V4_HEADER_SIZE = 108;

	private const int COMPRESSION_NONE = 0;
	private const int COMPRESSION_BIT_FIELDS = 3;

	/// <summary>
	/// 96 dots per inch
	/// </summary>
	private const int PIXELS_PER_METER = 3780;

	// The order of the choices for the bit depth. 0 stands for automatic.
	private static readonly ImmutableArray<int> bit_depths = [0, 32, 24, 8, 4, 1];

	public override string Id => "bmp";

	public override ImmutableArray<SaveOption> Options { get; } = [
		new () {
			Id = BIT_DEPTH,
			Kind = SaveOptionKind.Choice,
			Label = Translations.GetString ("Bit Depth"),
			Description = Translations.GetString ("Auto-detect chooses the smallest bit depth that doesn't change the image."),
			Default = 0,
			Choices = [
				Translations.GetString ("Auto-detect"),
				Translations.GetString ("32-bit"),
				Translations.GetString ("24-bit"),
				Translations.GetString ("8-bit"),
				Translations.GetString ("4-bit"),
				Translations.GetString ("1-bit"),
			],
		},
		new () {
			Id = DITHERING,
			Kind = SaveOptionKind.Number,
			Label = Translations.GetString ("Dithering level"),
			Default = 7,
			Maximum = ImageQuantizer.MAXIMUM_DITHER_LEVEL,
			IsRelevant = IsIndexed,
		},
	];

	private static bool IsIndexed (SaveOptions options)
		=> bit_depths[options[BIT_DEPTH]] is > 0 and <= 8;

	public override EncodedImage Encode (ImageSurface image, SaveOptions options, CancellationToken cancellation = default)
	{
		Size size = image.GetSize ();
		int bitDepth = bit_depths[options[BIT_DEPTH]];

		if (bitDepth == 0 && !PixelConversion.IsOpaque (image))
			bitDepth = 32;

		if (bitDepth == 32) {
			ColorBgra[] translucentPixels = PixelConversion.ToStraightAlpha (image);

			return new EncodedImage (
				CreateFile (size, 32, [], (y, row) => CopyColors (translucentPixels, size, y, row, hasAlpha: true)),
				image.GetReadOnlyPixelData ().ToArray ());
		}

		ColorBgra[] pixels = PixelConversion.ToOpaque (image);

		IndexedImage? indexed = bitDepth switch {
			0 => ImageQuantizer.CreateExact (pixels, size, 256),
			24 => null,
			_ => ImageQuantizer.Quantize (pixels, size, 1 << bitDepth, options[DITHERING], alphaThreshold: 0, cancellation),
		};

		if (indexed is null)
			return new EncodedImage (
				CreateFile (size, 24, [], (y, row) => CopyColors (pixels, size, y, row, hasAlpha: false)),
				pixels);

		if (bitDepth == 0)
			bitDepth = IndexedImageBitDepth.GetSmallest (indexed, [1, 4, 8]);

		return new EncodedImage (
			CreateFile (size, bitDepth, indexed.Palette, (y, row) => CopyIndices (indexed, bitDepth, y, row)),
			PixelConversion.CreatePreview (indexed));
	}

	private delegate void RowWriter (int y, Span<byte> row);

	private static byte[] CreateFile (Size size, int bitDepth, ImmutableArray<ColorBgra> palette, RowWriter copyRow)
	{
		// The length of the rows is a multiple of four bytes.
		int rowLength = (size.Width * bitDepth + 31) / 32 * 4;
		int headerSize = bitDepth == 32 ? V4_HEADER_SIZE : INFO_HEADER_SIZE;
		int dataOffset = FILE_HEADER_SIZE + headerSize + 4 * palette.Length;
		int dataLength = checked(rowLength * size.Height);

		using MemoryStream stream = new (checked(dataOffset + dataLength));
		using BinaryWriter writer = new (stream);

		writer.Write ("BM"u8);
		writer.Write (dataOffset + dataLength);
		writer.Write (0); // Reserved
		writer.Write (dataOffset);

		writer.Write (headerSize);
		writer.Write (size.Width);
		writer.Write (size.Height); // The first row is the lowest row of the image.
		writer.Write ((short) 1); // Planes
		writer.Write ((short) bitDepth);
		writer.Write (bitDepth == 32 ? COMPRESSION_BIT_FIELDS : COMPRESSION_NONE);
		writer.Write (dataLength);
		writer.Write (PIXELS_PER_METER);
		writer.Write (PIXELS_PER_METER);
		writer.Write (palette.Length);
		writer.Write (0); // Number of important colors

		if (headerSize == V4_HEADER_SIZE) {
			writer.Write (0x00FF0000); // Red
			writer.Write (0x0000FF00); // Green
			writer.Write (0x000000FF); // Blue
			writer.Write (0xFF000000); // Alpha
			writer.Write ("BGRs"u8); // The color space is sRGB.
			writer.Write (new byte[48]); // These values aren't used for sRGB.
		}

		foreach (ColorBgra color in palette) {
			writer.Write (color.B);
			writer.Write (color.G);
			writer.Write (color.R);
			writer.Write ((byte) 0);
		}

		byte[] row = new byte[rowLength];

		for (int y = size.Height - 1; y >= 0; y--) {
			copyRow (y, row);
			writer.Write (row);
		}

		writer.Flush ();
		return stream.ToArray ();
	}

	private static void CopyColors (ColorBgra[] pixels, Size size, int y, Span<byte> row, bool hasAlpha)
	{
		int position = 0;

		foreach (ColorBgra pixel in pixels.AsSpan (y * size.Width, size.Width)) {

			row[position++] = pixel.B;
			row[position++] = pixel.G;
			row[position++] = pixel.R;

			if (hasAlpha)
				row[position++] = pixel.A;
		}
	}

	private static void CopyIndices (IndexedImage image, int bitDepth, int y, Span<byte> row)
	{
		row.Clear ();

		int bit = 0;

		foreach (byte index in image.Indices.AsSpan (y * image.Size.Width, image.Size.Width)) {
			row[bit / 8] |= (byte) (index << (8 - bitDepth - bit % 8));
			bit += bitDepth;
		}
	}
}
