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
	internal const string ERROR_METRIC = "error-metric";
	internal const string DITHERING = "dithering";
	internal const string CUBE_MAP = "cube-map";
	internal const string MIP_MAPS = "mip-maps";
	internal const string RESAMPLING = "mip-map-resampling";
	internal const string GAMMA_CORRECTION = "mip-map-gamma-correction";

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
			Id = ERROR_METRIC,
			Kind = SaveOptionKind.Choice,
			Label = Translations.GetString ("Error Metric"),
			Description = Translations.GetString ("The perceptual metric prefers the colors to which the eye is most sensitive. The uniform metric is better for data."),
			Default = 0,
			Choices = [
				Translations.GetString ("Uniform"),
				Translations.GetString ("Perceptual"),
			],
			IsRelevant = options => GetFormat (options).SupportsPerceptualColors,
		},
		new () {
			Id = DITHERING,
			Kind = SaveOptionKind.Switch,
			Label = Translations.GetString ("Error Diffusion Dithering"),
			Description = Translations.GetString ("Gradients have less visible steps."),
			Default = 0,
			IsRelevant = options => GetFormat (options).SupportsDithering,
		},
		new () {
			Id = CUBE_MAP,
			Kind = SaveOptionKind.Switch,
			Label = Translations.GetString ("Cube Map from Crossed Image"),
			Description = Translations.GetString ("The image contains the six sides of an unfolded cube, with 4x3 or 3x4 squares."),
			Default = 0,
		},
		new () {
			Id = MIP_MAPS,
			Kind = SaveOptionKind.Switch,
			Label = Translations.GetString ("Generate Mip Maps"),
			Description = Translations.GetString ("The file also contains smaller versions of the image, which games use for distant objects."),
			Default = 0,
		},
		new () {
			Id = RESAMPLING,
			Kind = SaveOptionKind.Choice,
			Label = Translations.GetString ("Mip Map Resampling"),
			Default = ResamplingModeExtensions.ResizeModes.IndexOf (ResamplingMode.Fant),
			Choices = [.. ResamplingModeExtensions.ResizeModes.Select (mode => mode.GetLabel ())],
			IsRelevant = options => options.IsOn (MIP_MAPS),
		},
		new () {
			Id = GAMMA_CORRECTION,
			Kind = SaveOptionKind.Switch,
			Label = Translations.GetString ("Use Gamma Correction"),
			Description = Translations.GetString ("The smaller images keep the brightness of fine details."),
			Default = 1,
			IsRelevant = options => options.IsOn (MIP_MAPS) && GetResamplingMode (options) != ResamplingMode.NearestNeighbor,
		},
	];

	private static DdsPixelFormat GetFormat (SaveOptions options)
		=> DdsPixelFormat.All[options[FORMAT]];

	private static ResamplingMode GetResamplingMode (SaveOptions options)
		=> ResamplingModeExtensions.ResizeModes[options[RESAMPLING]];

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

		Layer layer = document.Layers.AddNewLayer (Translations.GetString ("Background"));

		Span<ColorBgra> destination = layer.Surface.GetPixelData ();
		for (int i = 0; i < image.Pixels.Length; i++)
			destination[i] = image.Pixels[i].ToPremultipliedAlpha ();
		layer.Surface.MarkDirty ();

		return document;
	}

	public override EncodedImage Encode (ImageSurface image, SaveOptions options, CancellationToken cancellation = default)
	{
		DdsPixelFormat format = GetFormat (options);

		if (options.IsOn (CUBE_MAP))
			return EncodeCubeMap (image, options, cancellation);

		List<byte[]> levels = EncodeLevels (image, options, cancellation);

		using MemoryStream stream = new ();
		WriteHeader (stream, image.GetSize (), format, levels.Count, isCubeMap: false);
		foreach (byte[] level in levels)
			stream.Write (level);

		return new EncodedImage (stream.ToArray (), CreatePreview (levels[0], image.GetSize (), format));
	}

	private static EncodedImage EncodeCubeMap (ImageSurface image, SaveOptions options, CancellationToken cancellation)
	{
		Size size = image.GetSize ();

		if (CubeMap.GetFaceLength (size) is not int length)
			throw new UnsuitableImageException (Translations.GetString ("A cube map needs an image that consists of 4x3 or 3x4 squares."));

		DdsPixelFormat format = GetFormat (options);
		Size faceSize = new (length, length);
		ColorBgra[] preview = new ColorBgra[size.Width * size.Height];

		using MemoryStream stream = new ();
		using ImageSurface face = CairoExtensions.CreateImageSurface (Format.Argb32, length, length);

		for (int i = 0; i < CubeMap.FACE_COUNT; i++) {

			CubeMap.GetFace (image.GetReadOnlyPixelData (), size, i, face.GetPixelData ());
			face.MarkDirty ();

			List<byte[]> levels = EncodeLevels (face, options, cancellation);

			if (i == 0)
				WriteHeader (stream, faceSize, format, levels.Count, isCubeMap: true);

			foreach (byte[] level in levels)
				stream.Write (level);

			CubeMap.SetFace (preview, size, i, CreatePreview (levels[0], faceSize, format));
		}

		return new EncodedImage (stream.ToArray (), preview);
	}

	/// <returns>The data of the image, followed by its mip maps if they are requested</returns>
	private static List<byte[]> EncodeLevels (ImageSurface image, SaveOptions options, CancellationToken cancellation)
	{
		DdsPixelFormat format = GetFormat (options);

		DdsEncodingOptions encodingOptions = new (
			Bc7Partitions: bc7_partitions[options[SPEED]],
			IsPerceptual: options[ERROR_METRIC] == 1,
			HasDithering: options.IsOn (DITHERING));

		List<byte[]> levels = [EncodeLevel (image)];

		if (!options.IsOn (MIP_MAPS))
			return levels;

		ImageSurface current = image;

		try {
			while (current.Width > 1 || current.Height > 1) {

				ImageSurface next = ImageResampler.Resize (
					current,
					new Size (Math.Max (1, current.Width / 2), Math.Max (1, current.Height / 2)),
					GetResamplingMode (options),
					options.IsOn (GAMMA_CORRECTION));

				if (current != image)
					current.Dispose ();

				current = next;
				levels.Add (EncodeLevel (next));
			}
		} finally {
			if (current != image)
				current.Dispose ();
		}

		return levels;

		byte[] EncodeLevel (ImageSurface surface)
		{
			Size size = surface.GetSize ();
			ColorBgra[] pixels = PixelConversion.ToStraightAlpha (surface);

			if (encodingOptions.HasDithering)
				format.DitherPixels (pixels, size);

			int rowLength = format.GetRowLength (size.Width);
			int rowCount = format.GetRowCount (size.Height);
			byte[] data = new byte[checked(rowLength * rowCount)];

			Parallel.For (0, rowCount, new ParallelOptions { CancellationToken = cancellation }, row =>
				format.EncodeRow (pixels, size, row, encodingOptions, data.AsSpan (row * rowLength, rowLength)));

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

	private static void WriteHeader (Stream stream, Size size, DdsPixelFormat format, int levels, bool isCubeMap)
	{
		const uint HAS_STANDARD_VALUES = 0x1007;
		const uint HAS_ROW_LENGTH = 0x8;
		const uint HAS_LEVELS = 0x20000;
		const uint HAS_LENGTH = 0x80000;

		const uint IS_TEXTURE = 0x1000;
		const uint IS_TEXTURE_WITH_LEVELS = 0x400008;

		const uint HAS_SEVERAL_IMAGES = 0x8;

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
			writer.Write (
				(format.Masks.IsGray ? DdsReader.PIXELS_ARE_GRAY : format.Masks.IsSigned ? DdsReader.PIXELS_ARE_SIGNED : PIXELS_HAVE_COLORS) |
				(format.Masks.Alpha != 0 ? DdsReader.PIXELS_HAVE_ALPHA : 0));
			writer.Write (0);
			writer.Write (format.Masks.BitsPerPixel);
			writer.Write (format.Masks.Red);
			writer.Write (format.Masks.IsGray ? 0 : format.Masks.Green);
			writer.Write (format.Masks.IsGray ? 0 : format.Masks.Blue);
			writer.Write (format.Masks.Alpha);
		}

		writer.Write (IS_TEXTURE | (levels > 1 ? IS_TEXTURE_WITH_LEVELS : 0) | (isCubeMap ? HAS_SEVERAL_IMAGES : 0));
		writer.Write (isCubeMap ? DdsReader.IS_CUBE_MAP | DdsReader.HAS_ALL_FACES : 0);
		writer.Write (new byte[12]); // Reserved

		if (hasExtendedHeader) {
			writer.Write (format.Number);
			writer.Write (TWO_DIMENSIONS);
			writer.Write (isCubeMap ? DdsReader.IS_CUBE_MAP_EXTENDED : 0);
			writer.Write (1); // Number of images
			writer.Write (0); // The meaning of the alpha channel is not specified.
		}
	}
}
