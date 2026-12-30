using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using Cairo;

namespace Pinta.Core;

/// <summary>
/// Creates HEIC or AVIF files. The formats only differ in the compression.
/// </summary>
public sealed class HeifExporter : ConfigurableExporter
{
	internal const string LOSSLESS = "lossless";
	internal const string QUALITY = "quality";
	internal const string SPEED = "speed";
	internal const string CHROMA_SUBSAMPLING = "chroma-subsampling";
	internal const string LOSSLESS_ALPHA = "lossless-alpha";
	internal const string PREMULTIPLIED_ALPHA = "premultiplied-alpha";

	// The order of the choices
	private static readonly ImmutableArray<string> chroma_subsamplings = ["420", "422", "444"];
	private static readonly ImmutableArray<string> av1_speeds = ["9", "6", "4", "2"];
	private static readonly ImmutableArray<string> hevc_presets = ["veryfast", "medium", "slow", "veryslow"];

	private readonly HeifLibrary.Compression compression;

	private HeifExporter (string id, HeifLibrary.Compression compression)
	{
		Id = id;
		this.compression = compression;
		Options = compression == HeifLibrary.Compression.Av1 ? [.. common_options, .. avif_options] : common_options;
	}

	public static bool IsAvailable
		=> HeifLibrary.IsAvailable;

	public static HeifExporter CreateHeic ()
		=> new ("heic", HeifLibrary.Compression.Hevc);

	public static HeifExporter CreateAvif ()
		=> new ("avif", HeifLibrary.Compression.Av1);

	public override string Id { get; }

	public override ImmutableArray<SaveOption> Options { get; }

	private static readonly ImmutableArray<SaveOption> common_options = [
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
			Default = 85,
			Maximum = 100,
			IsRelevant = options => !options.IsOn (LOSSLESS),
		},
		new () {
			Id = SPEED,
			Kind = SaveOptionKind.Choice,
			Label = Translations.GetString ("Encoder Preset"),
			Description = Translations.GetString ("A slower preset results in a smaller file."),
			Default = 1,
			Choices = [
				Translations.GetString ("Fast"),
				Translations.GetString ("Medium"),
				Translations.GetString ("Slow"),
				Translations.GetString ("Very Slow"),
			],
		},
		new () {
			Id = CHROMA_SUBSAMPLING,
			Kind = SaveOptionKind.Choice,
			Label = Translations.GetString ("Chroma Subsampling"),
			Description = Translations.GetString ("Colors can be saved with a lower resolution than the brightness."),
			Default = 1,
			Choices = [
				Translations.GetString ("4:2:0 (Best Compression)"),
				Translations.GetString ("4:2:2"),
				Translations.GetString ("4:4:4 (Best Quality)"),
			],
			IsRelevant = options => !options.IsOn (LOSSLESS),
		},
	];

	private static readonly ImmutableArray<SaveOption> avif_options = [
		new () {
			Id = LOSSLESS_ALPHA,
			Kind = SaveOptionKind.Switch,
			Label = Translations.GetString ("Lossless Alpha Compression"),
			Description = Translations.GetString ("The transparency is saved exactly."),
			Default = 0,
			IsRelevant = options => !options.IsOn (LOSSLESS),
		},
		new () {
			Id = PREMULTIPLIED_ALPHA,
			Kind = SaveOptionKind.Switch,
			Label = Translations.GetString ("Premultiplied Alpha"),
			Description = Translations.GetString ("Translucent images can become smaller. Some programs show such files with wrong colors."),
			Default = 0,
		},
	];

	public override EncodedImage Encode (ImageSurface image, SaveOptions options, CancellationToken cancellation = default)
	{
		bool hasAlpha = !PixelConversion.IsOpaque (image);
		bool isLossless = options.IsOn (LOSSLESS);
		bool isPremultiplied = hasAlpha && compression == HeifLibrary.Compression.Av1 && options.IsOn (PREMULTIPLIED_ALPHA);

		byte[] data = HeifLibrary.Encode (
			hasAlpha ? PixelConversion.ToRgba (image, isPremultiplied) : PixelConversion.ToRgb (image),
			image.GetSize (),
			hasAlpha,
			isPremultiplied,
			compression,
			isLossless ? null : options[QUALITY],
			GetParameters (options, isLossless));

		cancellation.ThrowIfCancellationRequested ();

		return new EncodedImage (data, PixelConversion.DecodePixels (data));
	}

	private IEnumerable<KeyValuePair<string, string>> GetParameters (SaveOptions options, bool isLossless)
	{
		yield return new ("chroma", isLossless ? "444" : chroma_subsamplings[options[CHROMA_SUBSAMPLING]]);

		if (compression == HeifLibrary.Compression.Av1) {
			yield return new ("speed", av1_speeds[options[SPEED]]);
			yield return new ("threads", System.Environment.ProcessorCount.ToString ());
			yield return new ("alpha-quality", options[QUALITY].ToString ());
			yield return new ("lossless-alpha", isLossless || options.IsOn (LOSSLESS_ALPHA) ? "true" : "false");
		} else {
			yield return new ("preset", hevc_presets[options[SPEED]]);

			// Some builds of the library only use one thread by default.
			yield return new ("x265:pools", System.Environment.ProcessorCount.ToString ());
		}
	}
}
