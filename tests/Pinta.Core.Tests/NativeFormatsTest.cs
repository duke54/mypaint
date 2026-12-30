using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Cairo;
using NUnit.Framework;

namespace Pinta.Core.Tests;

/// <summary>
/// Files are decoded with GdkPixbuf, so another implementation of the formats confirms that they are correct.
/// </summary>
[TestFixture]
internal sealed class NativeFormatsTest
{
	[OneTimeSetUp]
	public void Init ()
	{
		Cairo.Module.Initialize ();
		Gdk.Module.Initialize ();
	}

	private static ConfigurableExporter CreateExporter (string format)
	{
		var (isAvailable, create) = format switch {
			"webp" => (WebPExporter.IsAvailable, () => new WebPExporter ()),
			"jxl" => (JpegXlExporter.IsAvailable, () => new JpegXlExporter ()),
			"avif" => (HeifExporter.IsAvailable, HeifExporter.CreateAvif),
			"heic" => (HeifExporter.IsAvailable, HeifExporter.CreateHeic),
			"gif" => (true, (Func<ConfigurableExporter>) (() => new GifExporter ())),
			_ => throw new ArgumentException (format),
		};

		if (!isAvailable)
			Assert.Ignore ("The library is not installed.");

		return create ();
	}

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

	private static ImageSurface CreateSmoothImage (int width = 145, int height = 77, bool isTranslucent = false)
		=> CreateImage (width, height, (x, y) => ColorBgra.FromBgra (
			(byte) (x * 255 / width),
			(byte) (y * 255 / height),
			(byte) (128 + 100 * Math.Sin (x / 20.0)),
			isTranslucent ? (byte) (55 + (x + y) * 200 / (width + height)) : (byte) 255));

	private static (double Average, int Maximum) GetDifference (ColorBgra[] actual, ImageSurface expected)
	{
		ReadOnlySpan<ColorBgra> expectedPixels = expected.GetReadOnlyPixelData ();
		Assert.That (actual, Has.Length.EqualTo (expectedPixels.Length));

		double sum = 0;
		int maximum = 0;

		for (int i = 0; i < actual.Length; i++) {
			for (int channel = 0; channel < 4; channel++) {
				int difference = Math.Abs (actual[i][channel] - expectedPixels[i][channel]);
				sum += difference;
				maximum = Math.Max (maximum, difference);
			}
		}

		return (sum / actual.Length / 4, maximum);
	}

	[Test]
	public void Lossless (
		[Values ("webp", "jxl", "avif", "heic")] string format,
		[Values] bool isTranslucent)
	{
		ConfigurableExporter exporter = CreateExporter (format);
		using ImageSurface image = CreateSmoothImage (isTranslucent: isTranslucent);

		EncodedImage result = exporter.Encode (image, exporter.CreateDefaultOptions ().With ("lossless", 1));

		// Only the conversion between premultiplied and straight alpha is not exact.
		Assert.That (GetDifference (result.Preview, image).Maximum, Is.LessThanOrEqualTo (isTranslucent ? 1 : 0));
	}

	[Test]
	public void Quality (
		[Values ("webp", "jxl", "avif", "heic")] string format,
		[Values] bool isTranslucent)
	{
		ConfigurableExporter exporter = CreateExporter (format);
		using ImageSurface image = CreateSmoothImage (isTranslucent: isTranslucent);

		EncodedImage low = exporter.Encode (image, exporter.CreateDefaultOptions ().With ("quality", 10));
		EncodedImage high = exporter.Encode (image, exporter.CreateDefaultOptions ().With ("quality", 95));

		Assert.That (GetDifference (high.Preview, image).Average, Is.LessThan (2));
		Assert.That (GetDifference (low.Preview, image).Average, Is.InRange (GetDifference (high.Preview, image).Average, 12));
		Assert.That (low.Data, Has.Length.LessThan (high.Data.Length));
	}

	private static IEnumerable<TestCaseData> OptionCases
		=> from format in new[] { "webp", "jxl", "avif", "heic" }
		   let options = format switch {
			   "webp" => new WebPExporter ().Options,
			   "jxl" => new JpegXlExporter ().Options,
			   _ => HeifExporter.CreateAvif ().Options,
		   }
		   from option in options
		   let maximum = option.Kind == SaveOptionKind.Choice ? option.Choices.Length - 1 : option.Maximum
		   from value in new[] { option.Minimum, maximum }.Distinct ()
		   select new TestCaseData (format, option.Id, value);

	/// <summary>
	/// The extreme values of all options must be accepted, also for a tiny image.
	/// </summary>
	[TestCaseSource (nameof (OptionCases))]
	public void AllOptions (string format, string option, int value)
	{
		ConfigurableExporter exporter = CreateExporter (format);

		using ImageSurface image = CreateSmoothImage ();
		using ImageSurface tinyImage = CreateSmoothImage (1, 1);

		SaveOptions options = exporter.CreateDefaultOptions ().With (option, value);
		Assert.That (GetDifference (exporter.Encode (image, options).Preview, image).Average, Is.LessThan (25));
		Assert.That (exporter.Encode (tinyImage, options).Preview, Has.Length.EqualTo (1));
	}

	[Test]
	public void WebP_ResolutionCanBeAdded ([Values] bool isLossless, [Values] bool isTranslucent)
	{
		ConfigurableExporter exporter = CreateExporter ("webp");
		using ImageSurface image = CreateSmoothImage (isTranslucent: isTranslucent);

		EncodedImage original = exporter.Encode (image, exporter.CreateDefaultOptions ().With ("lossless", isLossless ? 1 : 0));
		ImageResolution resolution = new (150, LengthUnit.Inch);
		byte[] file = ImageFileResolution.Write (original.Data, resolution);

		using MemoryStream stream = new (file);
		Assert.That (ImageFileResolution.Read (stream), Is.EqualTo (resolution));
		Assert.That (PixelConversion.DecodePixels (file), Is.EqualTo (original.Preview));
	}

	[Test]
	public void WebP_CanBeCancelled ()
	{
		ConfigurableExporter exporter = CreateExporter ("webp");
		using ImageSurface image = CreateSmoothImage ();
		using CancellationTokenSource cancellation = new ();
		cancellation.Cancel ();
		Assert.That (() => exporter.Encode (image, exporter.CreateDefaultOptions (), cancellation.Token), Throws.InstanceOf<OperationCanceledException> ());
	}

	[Test]
	public void WebP_TooLarge ()
	{
		ConfigurableExporter exporter = CreateExporter ("webp");
		using ImageSurface image = CairoExtensions.CreateImageSurface (Format.Argb32, 16384, 1);
		Assert.That (() => exporter.Encode (image, exporter.CreateDefaultOptions ()), Throws.InvalidOperationException);
	}

	/// <summary>
	/// The number of colors determines the number of bits, and noise leads to the largest number of codes.
	/// </summary>
	[Test]
	public void Gif_Exact ([Values (1, 2, 3, 4, 5, 16, 17, 100, 255, 256)] int colors, [Values (1, 2, 300)] int width, [Values] bool isTransparent)
	{
		GifExporter exporter = new ();
		Random random = new (1);
		using ImageSurface image = CreateImage (width, 211, (_, _) => {
			int number = random.Next (colors);
			return isTransparent && number == 0 ? ColorBgra.Transparent : ColorBgra.FromBgr ((byte) number, (byte) (255 - number), (byte) (number * 7));
		});

		EncodedImage result = exporter.Encode (image, exporter.CreateDefaultOptions ());
		Assert.That (GetDifference (result.Preview, image).Maximum, Is.Zero);
		Assert.That (PixelConversion.DecodePixels (result.Data), Is.EqualTo (result.Preview));
	}

	[Test]
	public void Gif_ManyColors ([Values] bool isTranslucent)
	{
		GifExporter exporter = new ();
		using ImageSurface image = CreateSmoothImage (isTranslucent: isTranslucent);
		EncodedImage result = exporter.Encode (image, exporter.CreateDefaultOptions ());

		Assert.That (PixelConversion.DecodePixels (result.Data), Is.EqualTo (result.Preview));
		Assert.That (result.Preview.All (color => color.A is 0 or 255));

		if (!isTranslucent)
			Assert.That (GetDifference (result.Preview, image).Average, Is.LessThan (8));
	}

	/// <summary>
	/// Alpha is exact, and the colors have the same quality.
	/// </summary>
	[Test]
	public void Avif_LosslessAlpha ([Values] bool isPremultiplied)
	{
		ConfigurableExporter exporter = CreateExporter ("avif");
		using ImageSurface image = CreateSmoothImage (isTranslucent: true);
		SaveOptions options = exporter.CreateDefaultOptions ().With (HeifExporter.PREMULTIPLIED_ALPHA, isPremultiplied ? 1 : 0);

		ColorBgra[] lossy = exporter.Encode (image, options.With (HeifExporter.QUALITY, 30)).Preview;
		ColorBgra[] exact = exporter.Encode (image, options.With (HeifExporter.QUALITY, 30).With (HeifExporter.LOSSLESS_ALPHA, 1)).Preview;

		byte[] expected = [.. image.GetReadOnlyPixelData ().ToArray ().Select (pixel => pixel.A)];
		Assert.That (lossy.Select (pixel => pixel.A), Is.Not.EqualTo (expected));
		Assert.That (exact.Select (pixel => pixel.A), Is.EqualTo (expected));
	}

	[Test]
	public void Avif_PremultipliedAlpha ([Values] bool isLossless)
	{
		ConfigurableExporter exporter = CreateExporter ("avif");
		using ImageSurface image = CreateSmoothImage (isTranslucent: true);
		SaveOptions options = exporter.CreateDefaultOptions ()
			.With (HeifExporter.PREMULTIPLIED_ALPHA, 1)
			.With (HeifExporter.LOSSLESS, isLossless ? 1 : 0);

		var (average, maximum) = GetDifference (exporter.Encode (image, options).Preview, image);
		Assert.That (average, Is.LessThan (isLossless ? 0.6 : 2));
		Assert.That (maximum, Is.LessThan (isLossless ? 3 : 16));
	}
}
