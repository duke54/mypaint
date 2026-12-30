using System.Collections.Immutable;
using System.Threading;
using Cairo;

namespace Pinta.Core;

public sealed class JpegXlExporter : ConfigurableExporter
{
	internal const string LOSSLESS = "lossless";
	internal const string QUALITY = "quality";
	internal const string EFFORT = "effort";

	public static bool IsAvailable
		=> JpegXlLibrary.IsAvailable;

	public override string Id => "jxl";

	public override ImmutableArray<SaveOption> Options { get; } = [
		new () {
			Id = LOSSLESS,
			Kind = SaveOptionKind.Switch,
			Label = Translations.GetString ("Lossless"),
			Description = Translations.GetString ("The saved image has exactly the same colors. The file is larger."),
			Default = 0,
		},
		new () {
			Id = QUALITY,
			Kind = SaveOptionKind.Number,
			Label = Translations.GetString ("Quality"),
			Description = Translations.GetString ("A lower quality results in a smaller file."),
			Default = 90,
			Minimum = 1,
			Maximum = 100,
			IsRelevant = options => !options.IsOn (LOSSLESS),
		},
		new () {
			Id = EFFORT,
			Kind = SaveOptionKind.Number,
			Label = Translations.GetString ("Effort"),
			Description = Translations.GetString ("A higher effort results in a smaller file, but saving takes longer."),
			Default = 7,
			Minimum = 1,
			Maximum = 9,
		},
	];

	public override EncodedImage Encode (ImageSurface image, SaveOptions options, CancellationToken cancellation = default)
	{
		bool hasAlpha = !PixelConversion.IsOpaque (image);

		byte[] data = JpegXlLibrary.Encode (
			hasAlpha ? PixelConversion.ToRgba (image) : PixelConversion.ToRgb (image),
			image.GetSize (),
			hasAlpha,
			options.IsOn (LOSSLESS) ? null : options[QUALITY],
			options[EFFORT]);

		cancellation.ThrowIfCancellationRequested ();

		return new EncodedImage (data, PixelConversion.DecodePixels (data));
	}
}
