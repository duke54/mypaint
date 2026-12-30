using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Cairo;

namespace Pinta.Core;

/// <summary>
/// The format DirectDraw Surface, which is used for the textures of games.
/// </summary>
public sealed class DdsFormat : ConfigurableExporter, IImageImporter
{
	internal const string FORMAT = "format";
	internal const string SPEED = "compression-speed";
	internal const string MIP_MAPS = "mip-maps";

	/// <summary>
	/// The number of divisions of each block that are tried for BC7
	/// </summary>
	private static readonly ImmutableArray<int> bc7_partitions = [0, 2, 16];

	public override string Id => "dds";

	public override ImmutableArray<SaveOption> Options { get; } = [
		new () {
			Id = FORMAT,
			Kind = SaveOptionKind.Choice,
			Label = Translations.GetString ("Format"),
			Description = Translations.GetString ("BC1 to BC7 are compressed. BC7 has the best quality, but older programs can't open it."),
			Default = 0,
			Choices = [.. DdsPixelFormat.All.Select (format => format.Label)],
		},
		new () {
			Id = SPEED,
			Kind = SaveOptionKind.Choice,
			Label = Translations.GetString ("BC7 Compression Speed"),
			Description = Translations.GetString ("A slower compression results in a better quality."),
			Default = 1,
			Choices = [
				Translations.GetString ("Fast"),
				Translations.GetString ("Medium"),
				Translations.GetString ("Slow"),
			],
			IsRelevant = options => GetFormat (options).Compression == DdsCompression.Bc7,
		},
		new () {
			Id = MIP_MAPS,
			Kind = SaveOptionKind.Switch,
			Label = Translations.GetString ("Generate Mip Maps"),
			Description = Translations.GetString ("The file also contains smaller versions of the image, which games use for distant objects."),
			Default = 0,
		},
	];

	private static DdsPixelFormat GetFormat (SaveOptions options)
		=> DdsPixelFormat.All[options[FORMAT]];

	public Document Import (Gio.File file)
	{
		using GioStream fileStream = new (file.Read (cancellable: null));
		using BufferedStream stream = new (fileStream, 1 << 16);

		DdsReader.Image image = DdsReader.Read (stream);

		Document document = new (
			PintaCore.Actions,
			PintaCore.Tools,
			PintaCore.Workspace,
			image.Size,
			file,
			Id);

		Layer layer = document.Layers.AddNewLayer (file.GetDisplayName ());

		Span<ColorBgra> destination = layer.Surface.GetPixelData ();
		for (int i = 0; i < image.Pixels.Length; i++)
			destination[i] = image.Pixels[i].ToPremultipliedAlpha ();
		layer.Surface.MarkDirty ();

		return document;
	}

	public override EncodedImage Encode (ImageSurface image, SaveOptions options, CancellationToken cancellation = default)
	{
		DdsPixelFormat format = GetFormat (options);
		List<byte[]> levels = [EncodeLevel (image)];

		if (options.IsOn (MIP_MAPS)) {

			ImageSurface current = image;

			while (current.Width > 1 || current.Height > 1) {

				ImageSurface next = ImageResampler.Resize (
					current,
					new Size (Math.Max (1, current.Width / 2), Math.Max (1, current.Height / 2)),
					ResamplingMode.Fant,
					gammaCorrection: true);

				if (current != image)
					current.Dispose ();

				levels.Add (EncodeLevel (next));
				current = next;
			}

			if (current != image)
				current.Dispose ();
		}

		using MemoryStream stream = new ();
		WriteHeader (stream, image.GetSize (), format, levels.Count);
		foreach (byte[] level in levels)
			stream.Write (level);

		return new EncodedImage (stream.ToArray (), CreatePreview (levels[0], image.GetSize (), format));

		byte[] EncodeLevel (ImageSurface surface)
		{
			Size size = surface.GetSize ();
			ColorBgra[] pixels = PixelConversion.ToStraightAlpha (surface);

			int rowLength = format.GetRowLength (size.Width);
			int rowCount = format.GetRowCount (size.Height);
			byte[] data = new byte[checked(rowLength * rowCount)];

			Parallel.For (0, rowCount, new ParallelOptions { CancellationToken = cancellation }, row =>
				format.EncodeRow (pixels, size, row, bc7_partitions[options[SPEED]], data.AsSpan (row * rowLength, rowLength)));

			return data;
		}
	}

	private static ColorBgra[] CreatePreview (byte[] data, Size size, DdsPixelFormat format)
	{
		ColorBgra[] result = new ColorBgra[size.Width * size.Height];
		int rowLength = format.GetRowLength (size.Width);

		Parallel.For (0, format.GetRowCount (size.Height), row => format.DecodeRow (data.AsSpan (row * rowLength, rowLength), result, size, row));

		for (int i = 0; i < result.Length; i++)
			result[i] = result[i].ToPremultipliedAlpha ();

		return result;
	}

	private static void WriteHeader (Stream stream, Size size, DdsPixelFormat format, int levels)
	{
		const uint HAS_STANDARD_VALUES = 0x1007;
		const uint HAS_ROW_LENGTH = 0x8;
		const uint HAS_LEVELS = 0x20000;
		const uint HAS_LENGTH = 0x80000;

		const uint IS_TEXTURE = 0x1000;
		const uint IS_TEXTURE_WITH_LEVELS = 0x400008;

		const uint PIXELS_HAVE_COLORS = 0x40;
		const int TWO_DIMENSIONS = 3;

		bool isCompressed = format.Compression != DdsCompression.None;
		int rowLength = format.GetRowLength (size.Width);

		using BinaryWriter writer = new (stream, Encoding.ASCII, leaveOpen: true);

		writer.Write ("DDS "u8);
		writer.Write (DdsReader.HEADER_LENGTH - 4);
		writer.Write (HAS_STANDARD_VALUES | (isCompressed ? HAS_LENGTH : HAS_ROW_LENGTH) | (levels > 1 ? HAS_LEVELS : 0));
		writer.Write (size.Height);
		writer.Write (size.Width);
		writer.Write (isCompressed ? rowLength * format.GetRowCount (size.Height) : rowLength);
		writer.Write (0); // Depth
		writer.Write (levels > 1 ? levels : 0);
		writer.Write (new byte[44]); // Reserved

		bool hasExtendedHeader = format.Number != 0;
		string? code = hasExtendedHeader ? "DX10" : format.FourCharacterCode;

		writer.Write (32); // Length of the description of the pixels

		if (code is not null) {
			writer.Write (DdsReader.PIXELS_HAVE_CODE);
			writer.Write (Encoding.ASCII.GetBytes (code));
			writer.Write (new byte[20]);
		} else {
			writer.Write ((format.Masks.IsGray ? DdsReader.PIXELS_ARE_GRAY : PIXELS_HAVE_COLORS) | (format.Masks.Alpha != 0 ? DdsReader.PIXELS_HAVE_ALPHA : 0));
			writer.Write (0);
			writer.Write (format.Masks.BitsPerPixel);
			writer.Write (format.Masks.Red);
			writer.Write (format.Masks.IsGray ? 0 : format.Masks.Green);
			writer.Write (format.Masks.IsGray ? 0 : format.Masks.Blue);
			writer.Write (format.Masks.Alpha);
		}

		writer.Write (IS_TEXTURE | (levels > 1 ? IS_TEXTURE_WITH_LEVELS : 0));
		writer.Write (new byte[16]); // Other properties, and reserved

		if (hasExtendedHeader) {
			writer.Write (format.Number);
			writer.Write (TWO_DIMENSIONS);
			writer.Write (0); // Other properties
			writer.Write (1); // Number of images
			writer.Write (0); // The meaning of the alpha channel is not specified.
		}
	}
}
