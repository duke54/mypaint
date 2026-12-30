using System;
using Cairo;
using NUnit.Framework;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class ImageTransformerTest
{
	private const int SIZE = 32;

	[OneTimeSetUp]
	public void Init ()
	{
		Module.Initialize ();
	}

	private static Matrix CreateMatrix (double angle, double scaleX, double scaleY, double x, double y)
	{
		Matrix result = CairoExtensions.CreateIdentityMatrix ();
		result.Translate (x, y);
		result.Rotate (angle);
		result.Scale (scaleX, scaleY);
		return result;
	}

	private static ImageSurface CreateImage (Func<int, int, ColorBgra> getColor, int size = SIZE)
	{
		ImageSurface result = CairoExtensions.CreateImageSurface (Format.Argb32, size, size);
		Span<ColorBgra> pixels = result.GetPixelData ();

		for (int y = 0; y < size; y++)
			for (int x = 0; x < size; x++)
				pixels[y * size + x] = getColor (x, y);

		result.MarkDirty ();
		return result;
	}

	private static ColorBgra Gray (int value)
		=> ColorBgra.FromBgra ((byte) value, (byte) value, (byte) value, 255);

	private static ImageSurface CreateNoise ()
	{
		Random random = new (1);
		return CreateImage ((_, _) => ColorBgra.FromBgra ((byte) random.Next (256), (byte) random.Next (256), (byte) random.Next (256), 255));
	}

	private static ColorBgra Get (ImageSurface image, int x, int y)
		=> image.GetReadOnlyPixelData ()[y * image.Width + x];

	[Test]
	public void MovingDoesNotChangePixels ([Values] TransformSampling sampling)
	{
		using ImageSurface source = CreateNoise ();
		using ImageSurface result = ImageTransformer.Transform (source, CreateMatrix (0, 1, 1, 5, -3), new RectangleI (0, 0, SIZE, SIZE), sampling);

		for (int y = 0; y < SIZE; y++)
			for (int x = 0; x < SIZE; x++)
				Assert.That (Get (result, x, y), Is.EqualTo (x >= 5 && y < SIZE - 3 ? Get (source, x - 5, y + 3) : ColorBgra.Transparent));
	}

	[Test]
	public void QuarterTurnDoesNotChangePixels ([Values] TransformSampling sampling)
	{
		using ImageSurface source = CreateNoise ();
		using ImageSurface result = ImageTransformer.Transform (source, CreateMatrix (Math.PI / 2, 1, 1, SIZE, 0), new RectangleI (0, 0, SIZE, SIZE), sampling);

		for (int y = 0; y < SIZE; y++) {
			for (int x = 0; x < SIZE; x++) {
				ColorBgra expected = Get (source, y, SIZE - 1 - x);
				ColorBgra actual = Get (result, x, y);
				Assert.That (Math.Abs (actual.R - expected.R) + Math.Abs (actual.G - expected.G) + Math.Abs (actual.B - expected.B), Is.LessThanOrEqualTo (3));
			}
		}
	}

	[Test]
	public void AreaIsPartOfTheResult ([Values] TransformSampling sampling)
	{
		using ImageSurface source = CreateNoise ();
		Matrix transform = CreateMatrix (0.4, 1.3, 0.6, 10, 4);

		using ImageSurface complete = ImageTransformer.Transform (source, transform, new RectangleI (0, 0, SIZE, SIZE), sampling);
		using ImageSurface part = ImageTransformer.Transform (source, transform, new RectangleI (7, 11, 9, 5), sampling);

		for (int y = 0; y < part.Height; y++)
			for (int x = 0; x < part.Width; x++)
				Assert.That (Get (part, x, y), Is.EqualTo (Get (complete, x + 7, y + 11)));
	}

	/// <summary>
	/// Black and white columns become gray, unless only a single pixel is used.
	/// </summary>
	[TestCase (TransformSampling.NearestNeighborAntialiased)]
	[TestCase (TransformSampling.MultisampleBilinear)]
	[TestCase (TransformSampling.Bicubic)]
	[TestCase (TransformSampling.Anisotropic)]
	public void ReductionUsesAllPixels (TransformSampling sampling)
	{
		using ImageSurface source = CreateImage ((x, _) => Gray (x % 2 == 0 ? 0 : 255));
		using ImageSurface result = ImageTransformer.Transform (source, CreateMatrix (0, 0.25, 1, 0, 0), new RectangleI (0, 0, SIZE, SIZE), sampling);

		for (int x = 1; x < SIZE / 4 - 1; x++)
			Assert.That (Get (result, x, 10).G, Is.EqualTo (127).Within (4));
	}

	[Test]
	public void EnlargementWithNearestNeighborRepeatsPixels ()
	{
		using ImageSurface source = CreateNoise ();
		using ImageSurface result = ImageTransformer.Transform (source, CreateMatrix (0, 3, 2, 0, 0), new RectangleI (0, 0, 3 * SIZE, 2 * SIZE), TransformSampling.NearestNeighbor);

		for (int y = 0; y < result.Height; y++)
			for (int x = 0; x < result.Width; x++)
				Assert.That (Get (result, x, y), Is.EqualTo (Get (source, x / 3, y / 2)));
	}

	/// <summary>
	/// A smooth image is not changed much by a rotation, and the bicubic method has the smallest error.
	/// </summary>
	[Test]
	public void BicubicIsMoreAccurateThanBilinear ()
	{
		static double GetValue (double x, double y) => 128 + 60 * Math.Sin (x) + 60 * Math.Cos (y * 0.9);

		using ImageSurface source = CreateImage ((x, y) => Gray ((int) Math.Round (GetValue (x + 0.5, y + 0.5))));
		Matrix transform = CreateMatrix (0.5, 1, 1, 12, -4);
		Matrix inverse = transform.Clone ();
		inverse.Invert ();

		double GetError (TransformSampling sampling)
		{
			using ImageSurface result = ImageTransformer.Transform (source, transform, new RectangleI (0, 0, SIZE, SIZE), sampling);
			double sum = 0;
			int count = 0;

			for (int y = 0; y < SIZE; y++) {
				for (int x = 0; x < SIZE; x++) {
					PointD p = inverse.TransformPoint (new PointD (x + 0.5, y + 0.5));
					if (p.X < 3 || p.Y < 3 || p.X > SIZE - 3 || p.Y > SIZE - 3)
						continue;
					sum += Math.Abs (Get (result, x, y).G - GetValue (p.X, p.Y));
					count++;
				}
			}

			return sum / count;
		}

		double nearest = GetError (TransformSampling.NearestNeighbor);
		double bilinear = GetError (TransformSampling.Bilinear);
		double bicubic = GetError (TransformSampling.Bicubic);

		Assert.That (bicubic, Is.LessThan (3));
		Assert.That (bicubic, Is.LessThan (bilinear));
		Assert.That (bilinear, Is.LessThan (nearest));
	}

	[Test]
	public void ColorsStayPremultiplied ([Values] TransformSampling sampling)
	{
		using ImageSurface source = CreateImage ((x, y) => (x + y) % 3 == 0 ? ColorBgra.FromBgra (0, 255, 100, 255) : ColorBgra.Transparent);
		using ImageSurface result = ImageTransformer.Transform (source, CreateMatrix (0.7, 1.7, 0.9, 15, 0), new RectangleI (-10, -10, 60, 60), sampling);

		foreach (ColorBgra pixel in result.GetReadOnlyPixelData ()) {
			Assert.That (pixel.G, Is.LessThanOrEqualTo (pixel.A));
			Assert.That (pixel.R, Is.LessThanOrEqualTo (pixel.A));
		}
	}

	[Test]
	public void CollapsedImageIsTransparent ()
	{
		using ImageSurface source = CreateNoise ();
		using ImageSurface result = ImageTransformer.Transform (source, CreateMatrix (0, 0, 1, 5, 5), new RectangleI (0, 0, SIZE, SIZE), TransformSampling.Bicubic);

		foreach (ColorBgra pixel in result.GetReadOnlyPixelData ())
			Assert.That (pixel, Is.EqualTo (ColorBgra.Transparent));
	}
}
