using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cairo;
using GdkPixbuf;
using NUnit.Framework;

namespace Pinta.Core.Tests;

/// <summary>
/// The created files are loaded with GdkPixbuf, so another implementation of the formats confirms that they are correct.
/// </summary>
[TestFixture]
internal sealed class SaveOptionsTest
{
	// The indices of the choices for the bit depth
	private const int PNG_32 = 1, PNG_24 = 2, PNG_8 = 3, PNG_4 = 4, PNG_2 = 5, PNG_1 = 6;
	private const int BMP_32 = 1, BMP_24 = 2, BMP_8 = 3, BMP_4 = 4, BMP_1 = 5;
	private const int TGA_32 = 1, TGA_24 = 2;

	[OneTimeSetUp]
	public void Init ()
	{
		Cairo.Module.Initialize ();
		Gdk.Module.Initialize ();
	}

	#region Images

	private static ImageSurface CreateImage (int width, int height, Func<int, int, ColorBgra> getColor)
	{
		ImageSurface result = CairoExtensions.CreateImageSurface (Format.Argb32, width, height);
		Span<ColorBgra> pixels = result.GetPixelData ();

		for (int y = 0; y < height; y++)
			for (int x = 0; x < width; x++)
				pixels[y * width + x] = getColor (x, y).ToPremultipliedAlpha ();

		result.MarkDirty ();
		return result;
	}

	/// <summary>
	/// The sizes aren't multiples of 8, because some rows of pixels don't fill the last byte.
	/// </summary>
	private static ImageSurface CreateOpaqueImage ()
		=> CreateImage (45, 37, (x, y) => ColorBgra.FromBgr ((byte) (x * 5), (byte) (y * 6), (byte) (x * y % 256)));

	private static ImageSurface CreateTranslucentImage ()
		=> CreateImage (45, 37, (x, y) => ColorBgra.FromBgra ((byte) (x * 5), (byte) (y * 6), 100, (byte) (x * 255 / 44)));

	/// <param name="colors">The number of different gray values</param>
	private static ImageSurface CreateGrayImage (int colors)
	{
		Random random = new (1);

		return CreateImage (45, 37, (_, _) => {
			byte value = (byte) (random.Next (colors) * 255 / (colors - 1));
			return ColorBgra.FromBgr (value, value, value);
		});
	}

	private static ColorBgra[] GetPixels (ImageSurface image)
		=> image.GetReadOnlyPixelData ().ToArray ();

	private static ColorBgra[] Load (byte[] file)
	{
		using Pixbuf pixbuf = LoadPixbuf (file);
		using ImageSurface surface = CairoExtensions.CreateImageSurface (Format.Argb32, pixbuf.Width, pixbuf.Height);
		using Context g = new (surface);
		g.DrawPixbuf (pixbuf, PointD.Zero);
		return GetPixels (surface);
	}

	private static Pixbuf LoadPixbuf (byte[] file)
	{
		using GLib.Bytes bytes = GLib.Bytes.New (file);
		using Gio.MemoryInputStream stream = Gio.MemoryInputStream.NewFromBytes (bytes);
		return Pixbuf.NewFromStream (stream, null)!;
	}

	/// <summary>
	/// The conversions between premultiplied and straight alpha can change the values by a small amount.
	/// </summary>
	private static void AssertSimilar (ColorBgra[] actual, ColorBgra[] expected, int tolerance)
	{
		Assert.That (actual, Has.Length.EqualTo (expected.Length));

		int largestDifference = actual.Zip (expected, (first, second) => new[] {
			Math.Abs (first.B - second.B),
			Math.Abs (first.G - second.G),
			Math.Abs (first.R - second.R),
			Math.Abs (first.A - second.A),
		}.Max ()).Max ();

		Assert.That (largestDifference, Is.LessThanOrEqualTo (tolerance));
	}

	#endregion

	private static SaveOptions CreateOptions (ConfigurableExporter exporter, params (string Id, int Value)[] values)
		=> values.Aggregate (exporter.CreateDefaultOptions (), (options, value) => options.With (value.Id, value.Value));

	private static int GetPngBitDepth (byte[] file)
		=> (file[25] switch { 2 => 3, 6 => 4, _ => 1 }) * file[24];

	private static int GetBmpBitDepth (byte[] file)
		=> BitConverter.ToInt16 (file, 28);

	#region PNG

	[Test]
	public void Png_WithoutLoss ([Values (0, 1)] int interlaced, [Values] bool isTranslucent)
	{
		PngExporter exporter = new ();
		using ImageSurface image = isTranslucent ? CreateTranslucentImage () : CreateOpaqueImage ();

		EncodedImage result = exporter.Encode (image, CreateOptions (exporter, (PngExporter.INTERLACED, interlaced)));

		Assert.That (GetPngBitDepth (result.Data), Is.EqualTo (isTranslucent ? 32 : 24));
		Assert.That (result.Preview, Is.EqualTo (GetPixels (image)));
		AssertSimilar (Load (result.Data), GetPixels (image), isTranslucent ? 1 : 0);
	}

	[TestCase (2, 1)]
	[TestCase (4, 2)]
	[TestCase (5, 4)]
	[TestCase (16, 4)]
	[TestCase (17, 8)]
	[TestCase (200, 8)]
	public void Png_AutoDetectChoosesSmallestDepth (int colors, int expectedBitDepth)
	{
		PngExporter exporter = new ();
		using ImageSurface image = CreateGrayImage (colors);

		EncodedImage result = exporter.Encode (image, exporter.CreateDefaultOptions ());

		Assert.That (GetPngBitDepth (result.Data), Is.EqualTo (expectedBitDepth));
		Assert.That (result.Preview, Is.EqualTo (GetPixels (image)));
		Assert.That (Load (result.Data), Is.EqualTo (GetPixels (image)));
	}

	[Test]
	public void Png_ReducedColors (
		[Values (PNG_8, PNG_4, PNG_2, PNG_1)] int bitDepth,
		[Values (0, 8)] int dithering,
		[Values (0, 1)] int interlaced,
		[Values] bool isTranslucent)
	{
		PngExporter exporter = new ();
		using ImageSurface image = isTranslucent ? CreateTranslucentImage () : CreateOpaqueImage ();
		int expectedBitDepth = bitDepth switch { PNG_8 => 8, PNG_4 => 4, PNG_2 => 2, _ => 1 };

		EncodedImage result = exporter.Encode (image, CreateOptions (
			exporter,
			(PngExporter.BIT_DEPTH, bitDepth),
			(PngExporter.DITHERING, dithering),
			(PngExporter.INTERLACED, interlaced)));

		ColorBgra[] loaded = Load (result.Data);

		Assert.That (GetPngBitDepth (result.Data), Is.EqualTo (expectedBitDepth));
		Assert.That (loaded, Is.EqualTo (result.Preview));
		Assert.That (loaded.Distinct ().Count (), Is.InRange (2, 1 << expectedBitDepth));
	}

	[TestCase (0, 0)]
	[TestCase (128, 22)]
	[TestCase (255, 44)]
	public void Png_TransparencyThreshold (int threshold, int expectedTransparentColumns)
	{
		PngExporter exporter = new ();
		using ImageSurface image = CreateTranslucentImage ();

		EncodedImage result = exporter.Encode (image, CreateOptions (
			exporter,
			(PngExporter.BIT_DEPTH, PNG_8),
			(PngExporter.THRESHOLD, threshold)));

		ColorBgra[] firstRow = Load (result.Data)[..image.Width];

		Assert.That (firstRow.Count (pixel => pixel.A == 0), Is.EqualTo (expectedTransparentColumns).Within (1));
		Assert.That (firstRow.All (pixel => pixel.A is 0 or 255));
	}

	[Test]
	public void Png_WithoutTransparencyUsesWhiteBackground ()
	{
		PngExporter exporter = new ();
		using ImageSurface image = CreateImage (3, 1, (x, _) => ColorBgra.FromBgra (0, 0, 0, (byte) (x * 51)));

		EncodedImage result = exporter.Encode (image, CreateOptions (exporter, (PngExporter.BIT_DEPTH, PNG_24)));

		Assert.That (Load (result.Data).Select (pixel => (pixel.B, pixel.G, pixel.R, pixel.A)), Is.EqualTo (new[] {
			((byte) 255, (byte) 255, (byte) 255, (byte) 255),
			((byte) 204, (byte) 204, (byte) 204, (byte) 255),
			((byte) 153, (byte) 153, (byte) 153, (byte) 255),
		}));
	}

	/// <summary>
	/// An interlaced file consists of seven images. Some of them are empty for small sizes.
	/// </summary>
	[Test]
	public void Png_SmallSizes ([Range (1, 9)] int width, [Range (1, 9)] int height)
	{
		PngExporter exporter = new ();
		using ImageSurface image = CreateImage (width, height, (x, y) => ColorBgra.FromBgr ((byte) (x * 20), (byte) (y * 20), 0));

		foreach (int bitDepth in new[] { PNG_32, PNG_24, PNG_8 }) {

			EncodedImage result = exporter.Encode (image, CreateOptions (
				exporter,
				(PngExporter.BIT_DEPTH, bitDepth),
				(PngExporter.INTERLACED, 1)));

			Assert.That (Load (result.Data), Is.EqualTo (GetPixels (image)));
		}
	}

	/// <summary>
	/// The rows of large images are compressed in several parts.
	/// </summary>
	[Test]
	public void Png_LargeImage ()
	{
		PngExporter exporter = new ();
		Random random = new (1);
		using ImageSurface image = CreateImage (300, 700, (x, y) => ColorBgra.FromBgr ((byte) (x / 2), (byte) (y / 3), (byte) random.Next (20)));

		EncodedImage result = exporter.Encode (image, exporter.CreateDefaultOptions ());

		Assert.That (Load (result.Data), Is.EqualTo (GetPixels (image)));
	}

	[Test]
	public void Png_CanBeCancelled ()
	{
		PngExporter exporter = new ();
		using ImageSurface image = CreateOpaqueImage ();
		using CancellationTokenSource cancellation = new ();
		cancellation.Cancel ();

		Assert.That (
			() => exporter.Encode (image, exporter.CreateDefaultOptions (), cancellation.Token),
			Throws.InstanceOf<OperationCanceledException> ());
	}

	#endregion

	#region BMP

	[Test]
	public void Bmp_WithoutLoss ()
	{
		BmpExporter exporter = new ();
		using ImageSurface image = CreateOpaqueImage ();

		EncodedImage result = exporter.Encode (image, exporter.CreateDefaultOptions ());

		Assert.That (GetBmpBitDepth (result.Data), Is.EqualTo (24));
		Assert.That (result.Preview, Is.EqualTo (GetPixels (image)));
		Assert.That (Load (result.Data), Is.EqualTo (GetPixels (image)));
	}

	[Test]
	public void Bmp_WithTransparency ()
	{
		BmpExporter exporter = new ();
		using ImageSurface image = CreateTranslucentImage ();

		EncodedImage result = exporter.Encode (image, exporter.CreateDefaultOptions ());

		Assert.That (GetBmpBitDepth (result.Data), Is.EqualTo (32));
		AssertSimilar (Load (result.Data), GetPixels (image), 1);
	}

	[TestCase (2, 1)]
	[TestCase (3, 4)]
	[TestCase (16, 4)]
	[TestCase (17, 8)]
	public void Bmp_AutoDetectChoosesSmallestDepth (int colors, int expectedBitDepth)
	{
		BmpExporter exporter = new ();
		using ImageSurface image = CreateGrayImage (colors);

		EncodedImage result = exporter.Encode (image, exporter.CreateDefaultOptions ());

		Assert.That (GetBmpBitDepth (result.Data), Is.EqualTo (expectedBitDepth));
		Assert.That (Load (result.Data), Is.EqualTo (GetPixels (image)));
	}

	[TestCase (BMP_32, 32)]
	[TestCase (BMP_24, 24)]
	[TestCase (BMP_8, 8)]
	[TestCase (BMP_4, 4)]
	[TestCase (BMP_1, 1)]
	public void Bmp_ChosenDepth (int bitDepth, int expectedBitDepth)
	{
		BmpExporter exporter = new ();
		using ImageSurface image = CreateOpaqueImage ();

		EncodedImage result = exporter.Encode (image, CreateOptions (exporter, (BmpExporter.BIT_DEPTH, bitDepth)));

		Assert.That (GetBmpBitDepth (result.Data), Is.EqualTo (expectedBitDepth));
		Assert.That (Load (result.Data), Is.EqualTo (result.Preview));
	}

	#endregion

	#region TGA

	[Test]
	public void Tga_AllOptions ([Values (0, TGA_32, TGA_24)] int bitDepth, [Values (0, 1)] int compress, [Values] bool isTranslucent)
	{
		TgaExporter exporter = new ();
		using ImageSurface image = isTranslucent ? CreateTranslucentImage () : CreateOpaqueImage ();
		bool hasAlpha = bitDepth == TGA_32 || (bitDepth == 0 && isTranslucent);

		EncodedImage result = exporter.Encode (image, CreateOptions (
			exporter,
			(TgaExporter.BIT_DEPTH, bitDepth),
			(TgaExporter.COMPRESS, compress)));

		Assert.That (result.Data[16], Is.EqualTo (hasAlpha ? 32 : 24));
		Assert.That (result.Data[2], Is.EqualTo (compress == 1 ? 10 : 2));
		AssertSimilar (Load (result.Data), result.Preview, hasAlpha && isTranslucent ? 1 : 0);

		if (hasAlpha || !isTranslucent)
			Assert.That (result.Preview, Is.EqualTo (GetPixels (image)));
	}

	/// <summary>
	/// A packet of a compressed file contains at most 128 pixels.
	/// </summary>
	[Test]
	public void Tga_CompressesLongRuns ()
	{
		TgaExporter exporter = new ();
		using ImageSurface image = CreateImage (400, 20, (x, y) =>
			x < 300 || y % 2 == 0
			? ColorBgra.FromBgr (10, 20, 30)
			: ColorBgra.FromBgr ((byte) x, (byte) y, 0));

		EncodedImage result = exporter.Encode (image, exporter.CreateDefaultOptions ());

		Assert.That (Load (result.Data), Is.EqualTo (GetPixels (image)));
		Assert.That (result.Data, Has.Length.LessThan (5000));
	}

	#endregion

	#region JPEG

	[Test]
	public void Jpeg_QualityChangesSize ()
	{
		JpegExporter exporter = new ();
		using ImageSurface image = CreateOpaqueImage ();

		EncodedImage low = exporter.Encode (image, CreateOptions (exporter, (JpegExporter.QUALITY, 20)));
		EncodedImage high = exporter.Encode (image, CreateOptions (exporter, (JpegExporter.QUALITY, 95)));

		Assert.That (low.Data, Has.Length.LessThan (high.Data.Length));
		Assert.That (low.Preview, Is.Not.EqualTo (high.Preview));
		Assert.That (Load (high.Data), Is.EqualTo (high.Preview));
	}

	[Test]
	public void Jpeg_UsesWhiteBackground ()
	{
		JpegExporter exporter = new ();
		using ImageSurface image = CreateImage (16, 16, (_, _) => ColorBgra.Transparent);

		EncodedImage result = exporter.Encode (image, exporter.CreateDefaultOptions ());

		AssertSimilar (Load (result.Data), [.. Enumerable.Repeat (ColorBgra.White, 256)], 2);
	}

	#endregion

	#region Color reduction

	/// <summary>
	/// With dithering, a small area has a similar average brightness as in the original image.
	/// </summary>
	[Test]
	public void Dithering_KeepsBrightnessOfAreas ()
	{
		const int COLUMNS = 16;
		Size size = new (256, 64);
		ColorBgra[] pixels = [.. Enumerable.Range (0, size.Width * size.Height).Select (i => ColorBgra.FromBgr ((byte) i, (byte) i, (byte) i))];

		Assert.That (GetLargestDifference (ImageQuantizer.MAXIMUM_DITHER_LEVEL), Is.LessThan (GetLargestDifference (0) / 3));

		// The palette doesn't contain the darkest and the brightest color, so the borders can't have the original brightness.
		double GetLargestDifference (int ditherLevel)
		{
			IndexedImage result = ImageQuantizer.Quantize (pixels, size, 4, ditherLevel, 0, CancellationToken.None);

			return Enumerable.Range (2, size.Width / COLUMNS - 4).Max (area => {

				int[] positions = [.. Enumerable.Range (0, pixels.Length).Where (i => i % size.Width / COLUMNS == area)];

				return Math.Abs (
					positions.Average (i => pixels[i].G)
					- positions.Average (i => result.Palette[result.Indices[i]].G));
			});
		}
	}

	[Test]
	public void Quantize_KeepsFewColors ()
	{
		ColorBgra[] pixels = [ColorBgra.Red, ColorBgra.Green, ColorBgra.Blue, ColorBgra.FromBgra (1, 2, 3, 10)];

		IndexedImage result = ImageQuantizer.Quantize (pixels, new Size (2, 2), 4, 8, 128, CancellationToken.None);

		IEnumerable<ColorBgra> colors = result.Indices.Select (index => result.Palette[index]);
		Assert.That (colors, Is.EqualTo (new[] { ColorBgra.Red, ColorBgra.Green, ColorBgra.Blue, ColorBgra.Transparent }));
	}

	[Test]
	public void Quantize_FullyTransparentImage ()
	{
		IndexedImage result = ImageQuantizer.Quantize (new ColorBgra[4], new Size (2, 2), 2, 8, 128, CancellationToken.None);
		Assert.That (result.Palette, Is.EqualTo (new[] { ColorBgra.Transparent }));
	}

	#endregion
}
