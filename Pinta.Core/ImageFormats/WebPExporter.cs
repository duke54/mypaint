using System.Collections.Immutable;
using System.Threading;
using Cairo;

namespace Pinta.Core;

public sealed class WebPExporter : ConfigurableExporter
{
	internal const string LOSSLESS = "lossless";
	internal const string QUALITY = "quality";
	internal const string EFFORT = "effort";
	internal const string PRESET = "preset";

	public static bool IsAvailable
		=> WebPLibrary.IsAvailable;

	public override string Id => "webp";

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
			Default = 95,
			Maximum = 100,
			IsRelevant = options => !options.IsOn (LOSSLESS),
		},
		new () {
			Id = EFFORT,
			Kind = SaveOptionKind.Number,
			Label = Translations.GetString ("Effort"),
			Description = Translations.GetString ("A higher effort results in a smaller file, but saving takes longer."),
			Default = 4,
			Maximum = 6,
		},
		new () {
			Id = PRESET,
			Kind = SaveOptionKind.Choice,
			Label = Translations.GetString ("Preset"),
			Default = 0,
			Choices = [
				Translations.GetString ("Default"),
				Translations.GetString ("Picture"),
				Translations.GetString ("Photo"),
				Translations.GetString ("Drawing"),
				Translations.GetString ("Icon"),
				Translations.GetString ("Text"),
			],
			IsRelevant = options => !options.IsOn (LOSSLESS),
		},
	];

	public override EncodedImage Encode (ImageSurface image, SaveOptions options, CancellationToken cancellation = default)
	{
		// The quality determines the effort for lossless images.
		const int LOSSLESS_QUALITY = 75;

		bool isLossless = options.IsOn (LOSSLESS);

		byte[] data = WebPLibrary.Encode (
			PixelConversion.ToStraightAlpha (image),
			image.GetSize (),
			isLossless ? WebPLibrary.Preset.Default : (WebPLibrary.Preset) options[PRESET],
			isLossless ? LOSSLESS_QUALITY : options[QUALITY],
			options[EFFORT],
			isLossless,
			cancellation);

		return new EncodedImage (data, PixelConversion.DecodePixels (data));
	}
}
