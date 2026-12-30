using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading;
using Cairo;

namespace Pinta.Core;

public sealed class GifExporter : ConfigurableExporter
{
	internal const string DITHERING = "dithering";
	internal const string THRESHOLD = "threshold";

	private const int MAXIMUM_COLORS = 256;

	public override string Id => "gif";

	public override ImmutableArray<SaveOption> Options { get; } = [
		new () {
			Id = DITHERING,
			Kind = SaveOptionKind.Number,
			Label = Translations.GetString ("Dithering level"),
			Description = Translations.GetString ("This is only used for images with more than 256 colors."),
			Default = 7,
			Maximum = ImageQuantizer.MAXIMUM_DITHER_LEVEL,
		},
		new () {
			Id = THRESHOLD,
			Kind = SaveOptionKind.Number,
			Label = Translations.GetString ("Transparency threshold"),
			Description = Translations.GetString ("Pixels with a lower opacity become completely transparent."),
			Default = 128,
			Maximum = 255,
		},
	];

	public override EncodedImage Encode (ImageSurface image, SaveOptions options, CancellationToken cancellation = default)
	{
		Size size = image.GetSize ();

		if (size.Width > ushort.MaxValue || size.Height > ushort.MaxValue)
			// Translators: {0} is the number of pixels
			throw new InvalidOperationException (Translations.GetString ("The width and the height of GIF files can't be larger than {0} pixels.", ushort.MaxValue));

		// Pixels are either opaque or completely transparent.
		ColorBgra[] pixels = PixelConversion.ToStraightAlpha (image);
		for (int i = 0; i < pixels.Length; i++)
			pixels[i] = pixels[i].A < options[THRESHOLD] || pixels[i].A == 0
				? ColorBgra.Transparent
				: ColorBgra.FromBgra (pixels[i].B, pixels[i].G, pixels[i].R, 255);

		IndexedImage indexed =
			ImageQuantizer.CreateExact (pixels, size, MAXIMUM_COLORS)
			?? ImageQuantizer.Quantize (pixels, size, MAXIMUM_COLORS, options[DITHERING], alphaThreshold: 1, cancellation);

		return new EncodedImage (CreateFile (indexed), PixelConversion.CreatePreview (indexed));
	}

	private static byte[] CreateFile (IndexedImage image)
	{
		int bitDepth = 2;
		while (1 << bitDepth < image.Palette.Length)
			bitDepth++;

		int transparentIndex = image.Palette.Select ((color, index) => color.A == 0 ? index : -1).Max ();

		using MemoryStream stream = new ();
		using BinaryWriter writer = new (stream);

		writer.Write ("GIF89a"u8);
		writer.Write ((ushort) image.Size.Width);
		writer.Write ((ushort) image.Size.Height);
		writer.Write ((byte) (0x80 | 7 << 4 | bitDepth - 1)); // With a palette
		writer.Write ((byte) 0); // Background color
		writer.Write ((byte) 0); // Square pixels

		for (int i = 0; i < 1 << bitDepth; i++) {
			ColorBgra color = i < image.Palette.Length ? image.Palette[i] : ColorBgra.Black;
			writer.Write (color.R);
			writer.Write (color.G);
			writer.Write (color.B);
		}

		if (transparentIndex >= 0) {
			writer.Write ((ReadOnlySpan<byte>) [0x21, 0xF9, 4, 1, 0, 0]);
			writer.Write ((byte) transparentIndex);
			writer.Write ((byte) 0);
		}

		writer.Write ((byte) 0x2C); // The image covers the whole area.
		writer.Write (0);
		writer.Write ((ushort) image.Size.Width);
		writer.Write ((ushort) image.Size.Height);
		writer.Write ((byte) 0);

		writer.Write ((byte) bitDepth);
		byte[] data = Compress (image.Indices, bitDepth);

		for (int position = 0; position < data.Length; position += 255) {
			int length = Math.Min (255, data.Length - position);
			writer.Write ((byte) length);
			writer.Write (data, position, length);
		}

		writer.Write ((byte) 0); // End of the image
		writer.Write ((byte) 0x3B); // End of the file
		writer.Flush ();

		return stream.ToArray ();
	}

	/// <summary>
	/// The LZW compression: repeated sequences of pixels are replaced with codes that have 3 to 12 bits.
	/// </summary>
	private static byte[] Compress (byte[] indices, int bitDepth)
	{
		const int MAXIMUM_CODES = 4096;

		int clearCode = 1 << bitDepth;
		int endCode = clearCode + 1;

		using MemoryStream output = new ();
		uint bits = 0;
		int bitCount = 0;

		// The code for a known sequence followed by another pixel, or 0 if it doesn't exist yet
		ushort[] codes = new ushort[MAXIMUM_CODES << 8];
		int nextCode = endCode + 1;
		int codeSize = bitDepth + 1;

		Write (clearCode);

		int current = indices[0];

		foreach (byte index in indices.AsSpan (1)) {

			ref ushort code = ref codes[current << 8 | index];

			if (code != 0) {
				current = code;
				continue;
			}

			Write (current);

			if (nextCode < MAXIMUM_CODES) {
				// The decoder knows this code one step later.
				if (nextCode == 1 << codeSize)
					codeSize++;
				code = (ushort) nextCode++;
			} else {
				Write (clearCode);
				Array.Clear (codes);
				nextCode = endCode + 1;
				codeSize = bitDepth + 1;
			}

			current = index;
		}

		Write (current);

		if (nextCode == 1 << codeSize && codeSize < 12)
			codeSize++;

		Write (endCode);

		if (bitCount > 0)
			output.WriteByte ((byte) bits);

		return output.ToArray ();

		void Write (int code)
		{
			bits |= (uint) code << bitCount;
			bitCount += codeSize;

			while (bitCount >= 8) {
				output.WriteByte ((byte) bits);
				bits >>= 8;
				bitCount -= 8;
			}
		}
	}
}
