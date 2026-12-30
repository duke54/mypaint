using System.Collections.Immutable;
using System.Threading;
using Cairo;

namespace Pinta.Core;

public sealed class PngExporter : ConfigurableExporter
{
	internal const string BIT_DEPTH = "bit-depth";
	internal const string DITHERING = "dithering";
	internal const string THRESHOLD = "threshold";
	internal const string INTERLACED = "interlaced";

	// The order of the choices for the bit depth. 0 stands for automatic.
	private static readonly ImmutableArray<int> bit_depths = [0, 32, 24, 8, 4, 2, 1];

	public override string Id => "png";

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
				Translations.GetString ("2-bit"),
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
		new () {
			Id = THRESHOLD,
			Kind = SaveOptionKind.Number,
			Label = Translations.GetString ("Transparency threshold"),
			Description = Translations.GetString ("Pixels with a lower opacity become completely transparent."),
			Default = 128,
			Maximum = 255,
			IsRelevant = IsIndexed,
		},
		new () {
			Id = INTERLACED,
			Kind = SaveOptionKind.Switch,
			Label = Translations.GetString ("Interlaced"),
			Description = Translations.GetString ("While the file is loaded slowly, a web browser can already show a coarse version of the image."),
			Default = 0,
		},
	];

	private static bool IsIndexed (SaveOptions options)
		=> bit_depths[options[BIT_DEPTH]] is > 0 and <= 8;

	public override EncodedImage Encode (ImageSurface image, SaveOptions options, CancellationToken cancellation = default)
	{
		Size size = image.GetSize ();
		bool isInterlaced = options.IsOn (INTERLACED);
		int bitDepth = bit_depths[options[BIT_DEPTH]];

		if (IsIndexed (options)) {
			IndexedImage reduced = ImageQuantizer.Quantize (
				PixelConversion.ToStraightAlpha (image),
				size,
				1 << bitDepth,
				options[DITHERING],
				options[THRESHOLD],
				cancellation);

			return EncodeIndexed (reduced, bitDepth);
		}

		if (bitDepth == 0) {

			EncodedImage result = EncodeColors (PixelConversion.IsOpaque (image) ? 24 : 32);

			// The colors of smooth gradients can be compressed better than the positions in a palette.
			if (ImageQuantizer.CreateExact (PixelConversion.ToStraightAlpha (image), size, 256) is IndexedImage exact) {
				EncodedImage alternative = EncodeIndexed (exact, IndexedImageBitDepth.GetSmallest (exact, [1, 2, 4, 8]));
				if (alternative.Data.Length <= result.Data.Length)
					return alternative;
			}

			return result;
		}

		return EncodeColors (bitDepth);

		EncodedImage EncodeColors (int depth)
		{
			bool hasAlpha = depth == 32;
			ColorBgra[] pixels = hasAlpha ? PixelConversion.ToStraightAlpha (image) : PixelConversion.ToOpaque (image);

			return new EncodedImage (
				PngEncoder.Encode (pixels, size, hasAlpha, isInterlaced, cancellation),
				hasAlpha ? image.GetReadOnlyPixelData ().ToArray () : pixels);
		}

		EncodedImage EncodeIndexed (IndexedImage indexed, int depth)
			=> new (
				PngEncoder.Encode (indexed, depth, isInterlaced, cancellation),
				PixelConversion.CreatePreview (indexed));
	}
}
