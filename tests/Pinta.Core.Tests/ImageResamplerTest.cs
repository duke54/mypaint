using System;
using System.Linq;
using Cairo;
using NUnit.Framework;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class ImageResamplerTest
{
	[OneTimeSetUp]
	public void Initialize ()
	{
		Cairo.Module.Initialize ();
	}

	private static readonly ColorBgra black = ColorBgra.FromBgra (0, 0, 0, 255);
	private static readonly ColorBgra white = ColorBgra.FromBgra (255, 255, 255, 255);

	[Test]
	public void AreasWithOneColorKeepIt (
		[Values] ResamplingMode mode,
		[Values] bool gammaCorrection,
		[Values (1, 7, 40, 41, 133)] int newWidth)
	{
		ColorBgra color = ColorBgra.FromBgra (10, 100, 200, 255);
		using ImageSurface source = CreateSurface (new (40, 30), (_, _) => color);
		using ImageSurface result = ImageResampler.Resize (source, new (newWidth, 77), mode, gammaCorrection);

		Assert.That (result.GetSize (), Is.EqualTo (new Size (newWidth, 77)));
		foreach (ColorBgra pixel in result.GetReadOnlyPixelData ())
			Assert.That (pixel, Is.EqualTo (color));
	}

	[Test]
	public void TranslucentAreasKeepTheirColor ([Values] ResamplingMode mode, [Values] bool gammaCorrection)
	{
		ColorBgra color = ColorBgra.FromBgra (20, 60, 100, 128);
		using ImageSurface source = CreateSurface (new (9, 9), (_, _) => color);
		using ImageSurface result = ImageResampler.Resize (source, new (5, 14), mode, gammaCorrection);

		foreach (ColorBgra pixel in result.GetReadOnlyPixelData ()) {
			Assert.That (pixel.A, Is.EqualTo (color.A));
			Assert.That (pixel.R, Is.EqualTo (color.R).Within (1));
			Assert.That (pixel.G, Is.EqualTo (color.G).Within (1));
			Assert.That (pixel.B, Is.EqualTo (color.B).Within (1));
		}
	}

	/// <summary>
	/// All filters are symmetric, so a mirrored image has a mirrored result.
	/// </summary>
	[Test]
	public void ResultsAreSymmetric ([Values] ResamplingMode mode, [Values (11, 50)] int newSize)
	{
		// The number of pixels is odd, so that no result pixel is centered between two source pixels.
		const int SIZE = 23;
		byte Value (int i) => (byte) (i * 97 % 251);

		using ImageSurface source = CreateSurface (new (SIZE, SIZE), (x, y) => Gray (Value (x + 3 * y)));
		using ImageSurface mirrored = CreateSurface (new (SIZE, SIZE), (x, y) => Gray (Value (SIZE - 1 - x + 3 * (SIZE - 1 - y))));

		using ImageSurface result = ImageResampler.Resize (source, new (newSize, newSize), mode, true);
		using ImageSurface mirroredResult = ImageResampler.Resize (mirrored, new (newSize, newSize), mode, true);

		byte[] expected = [.. result.GetReadOnlyPixelData ().ToArray ().Reverse ().Select (c => c.G)];
		byte[] actual = [.. mirroredResult.GetReadOnlyPixelData ().ToArray ().Select (c => c.G)];

		for (int i = 0; i < expected.Length; i++)
			Assert.That (actual[i], Is.EqualTo (expected[i]).Within (1));
	}

	/// <summary>
	/// This is not true for <see cref="ResamplingMode.BicubicSmooth"/>, which always smooths the image.
	/// </summary>
	[TestCase (ResamplingMode.Adaptive)]
	[TestCase (ResamplingMode.Lanczos)]
	[TestCase (ResamplingMode.Bicubic)]
	[TestCase (ResamplingMode.Bilinear)]
	[TestCase (ResamplingMode.BilinearLowQuality)]
	[TestCase (ResamplingMode.Fant)]
	[TestCase (ResamplingMode.NearestNeighbor)]
	public void SameSizeKeepsTheImage (ResamplingMode mode)
	{
		using ImageSurface source = CreateSurface (new (20, 10), (x, y) => ColorBgra.FromBgra ((byte) (x * 12), (byte) (y * 25), (byte) (x * y), 255));
		using ImageSurface result = ImageResampler.Resize (source, source.GetSize (), mode, true);

		Assert.That (result.GetReadOnlyPixelData ().ToArray (), Is.EqualTo (source.GetReadOnlyPixelData ().ToArray ()));
	}

	/// <summary>
	/// Half of the light of a white area is sRGB value 188, not 128.
	/// </summary>
	[TestCase (false, 128)]
	[TestCase (true, 188)]
	public void GammaCorrectionPreservesBrightness (bool gammaCorrection, byte expected)
	{
		using ImageSurface source = CreateSurface (new (64, 64), (x, y) => (x + y) % 2 == 0 ? black : white);
		using ImageSurface result = ImageResampler.Resize (source, new (32, 32), ResamplingMode.Fant, gammaCorrection);

		foreach (ColorBgra pixel in result.GetReadOnlyPixelData ())
			Assert.That (pixel.G, Is.EqualTo (expected).Within (1));
	}

	/// <summary>
	/// Transparent pixels have no color, so they must not darken the edges of an object.
	/// </summary>
	[Test]
	public void TransparentPixelsDoNotAddColor ([Values] bool gammaCorrection)
	{
		using ImageSurface source = CreateSurface (new (64, 1), (x, _) => x < 31 ? ColorBgra.Zero : white);
		using ImageSurface result = ImageResampler.Resize (source, new (16, 1), ResamplingMode.Bilinear, gammaCorrection);

		foreach (ColorBgra pixel in result.GetReadOnlyPixelData ())
			Assert.That (pixel.G, Is.EqualTo (pixel.A).Within (1));
	}

	[Test]
	public void NearestNeighborCopiesPixels ()
	{
		using ImageSurface source = CreateSurface (new (3, 1), (x, _) => Gray ((byte) (x * 100)));
		using ImageSurface result = ImageResampler.Resize (source, new (6, 1), ResamplingMode.NearestNeighbor, true);

		Assert.That (
			result.GetReadOnlyPixelData ().ToArray ().Select (c => (int) c.R),
			Is.EqualTo (new[] { 0, 0, 100, 100, 200, 200 }));
	}

	[Test]
	public void AllModesAreOfferedOnce ()
	{
		Assert.That (ResamplingModeExtensions.ResizeModes, Is.EquivalentTo (Enum.GetValues<ResamplingMode> ()));
		Assert.That (ResamplingModeExtensions.ResizeModes.Select (m => m.GetLabel ()), Is.Unique);
	}

	private static ColorBgra Gray (byte value)
		=> ColorBgra.FromBgra (value, value, value, 255);

	private static ImageSurface CreateSurface (Size size, Func<int, int, ColorBgra> getColor)
	{
		ImageSurface result = CairoExtensions.CreateImageSurface (Format.Argb32, size.Width, size.Height);
		Span<ColorBgra> pixels = result.GetPixelData ();
		for (int y = 0; y < size.Height; y++)
			for (int x = 0; x < size.Width; x++)
				pixels[y * size.Width + x] = getColor (x, y);
		result.MarkDirty ();
		return result;
	}
}
