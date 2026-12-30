using System.Collections.Immutable;
using System.Threading;
using Cairo;
using GdkPixbuf;

namespace Pinta.Core;

public sealed class JpegExporter : ConfigurableExporter
{
	internal const string QUALITY = "quality";

	public override string Id => "jpeg";

	public override ImmutableArray<SaveOption> Options { get; } = [
		new () {
			Id = QUALITY,
			Kind = SaveOptionKind.Number,
			Label = Translations.GetString ("Quality"),
			Description = Translations.GetString ("A lower quality results in a smaller file."),
			Default = 95,
			Minimum = 1,
			Maximum = 100,
		},
	];

	public override EncodedImage Encode (ImageSurface image, SaveOptions options, CancellationToken cancellation = default)
	{
		// Some pixbuf formats can't save images with an alpha channel, if the file format has none.
		// (e.g. glycin does this for JPEG - bug #1774)
		using Pixbuf pixbuf = PixelConversion.ToOpaquePixbuf (image);

		byte[] data = pixbuf.SaveToBuffer ("jpeg", ["quality"], [options[QUALITY].ToString ()]);

		cancellation.ThrowIfCancellationRequested ();

		return new EncodedImage (data, PixelConversion.DecodeOpaquePixels (data));
	}
}
