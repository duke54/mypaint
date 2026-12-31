using System;
using Cairo;
using NUnit.Framework;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class ReducedSurfaceTest
{
	[OneTimeSetUp]
	public void Init ()
	{
		Module.Initialize ();
	}

	private static ImageSurface CreateImage (int width, int height)
	{
		ImageSurface result = CairoExtensions.CreateImageSurface (Format.Argb32, width, height);
		Span<ColorBgra> pixels = result.GetPixelData ();
		for (int i = 0; i < pixels.Length; i++)
			pixels[i] = ColorBgra.FromBgr ((byte) (i * 7), (byte) (i * 13), (byte) (i * 29));
		result.MarkDirty ();
		return result;
	}

	private static ColorBgra GetAverage (ImageSurface image, RectangleI square)
	{
		square = square.Intersect (image.GetBounds ());
		int b = 0, g = 0, r = 0;

		for (int y = square.Top; y <= square.Bottom; y++) {
			for (int x = square.Left; x <= square.Right; x++) {
				ColorBgra color = image.GetColorBgra (new PointI (x, y));
				b += color.B;
				g += color.G;
				r += color.R;
			}
		}

		double count = square.Width * square.Height;
		return ColorBgra.FromBgr ((byte) Math.Round (b / count), (byte) Math.Round (g / count), (byte) Math.Round (r / count));
	}

	[TestCase (12, 8, 4)]
	[TestCase (13, 9, 4)]
	[TestCase (13, 9, 3)]
	[TestCase (5, 3, 8)]
	[TestCase (5, 3, 1)]
	public void EveryPixelIsAnAverage (int width, int height, int factor)
	{
		using ImageSurface image = CreateImage (width, height);
		Size size = CairoExtensions.GetReducedSize (image.GetSize (), factor);
		using ImageSurface result = CairoExtensions.CreateImageSurface (Format.Argb32, size.Width, size.Height);
		CairoExtensions.ReduceSurface (image, result, factor, image.GetBounds ());

		for (int y = 0; y < size.Height; y++)
			for (int x = 0; x < size.Width; x++) {
				ColorBgra expected = GetAverage (image, new RectangleI (x * factor, y * factor, factor, factor));
				Assert.That (ColorBgra.ColorsWithinTolerance (result.GetColorBgra (new PointI (x, y)), expected, 1), $"{x}, {y}");
			}
	}

	[Test]
	public void UpdateOfAPartGivesTheSameResult ()
	{
		using ImageSurface image = CreateImage (50, 41);
		Size size = CairoExtensions.GetReducedSize (image.GetSize (), 4);
		using ImageSurface updated = CairoExtensions.CreateImageSurface (Format.Argb32, size.Width, size.Height);
		CairoExtensions.ReduceSurface (image, updated, 4, image.GetBounds ());

		RectangleI area = new (13, 22, 9, 6);
		for (int y = area.Top; y <= area.Bottom; y++)
			image.GetPixelData ().Slice (y * 50 + area.Left, area.Width).Fill (ColorBgra.White);
		image.MarkDirty ();

		using ImageSurface expected = CairoExtensions.CreateImageSurface (Format.Argb32, size.Width, size.Height);
		CairoExtensions.ReduceSurface (image, expected, 4, image.GetBounds ());
		CairoExtensions.ReduceSurface (image, updated, 4, area);
		Assert.That (updated.GetReadOnlyPixelData ().ToArray (), Is.EqualTo (expected.GetReadOnlyPixelData ().ToArray ()));
	}

	[Test]
	public void ThumbnailKeepsUniformColors ()
	{
		using ImageSurface image = CairoExtensions.CreateImageSurface (Format.Argb32, 333, 77);
		image.GetPixelData ().Fill (ColorBgra.FromBgra (10, 20, 30, 40));
		image.MarkDirty ();

		using ImageSurface result = image.CreateReducedSurface (20);
		Assert.That (result.GetSize (), Is.EqualTo (new Size (17, 4)));
		Assert.That (result.GetReadOnlyPixelData ().ToArray (), Is.All.EqualTo (ColorBgra.FromBgra (10, 20, 30, 40)));
	}
}
