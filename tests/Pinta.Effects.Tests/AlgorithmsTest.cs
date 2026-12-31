using System;
using System.Collections.Generic;
using System.Linq;
using Cairo;
using NUnit.Framework;
using Pinta.Core;

namespace Pinta.Effects.Tests;

/// <summary>
/// Compares the fast algorithms with the simplest possible calculation of the same result.
/// </summary>
[TestFixture]
internal sealed class AlgorithmsTest
{
	[OneTimeSetUp]
	public void Init ()
	{
		Cairo.Module.Initialize ();
	}

	/// <summary>
	/// Creates an image with random colors, of which some are transparent.
	/// </summary>
	private static ImageSurface CreateImage (int width, int height)
	{
		Random random = new (3);
		ImageSurface result = CairoExtensions.CreateImageSurface (Format.Argb32, width, height);
		foreach (ref ColorBgra pixel in result.GetPixelData ()) {
			byte alpha = random.Next (4) switch { 0 => 0, 1 => (byte) random.Next (256), _ => 255 };
			pixel = ColorBgra.FromBgra ((byte) random.Next (256), (byte) random.Next (256), (byte) random.Next (256), alpha).ToPremultipliedAlpha ();
		}
		result.MarkDirty ();
		return result;
	}

	private static byte[] GetChannels (ColorBgra color) => [color.B, color.G, color.R, color.A];

	/// <param name="expected">Returns the values of blue, green, red and alpha for a position.</param>
	private static void CheckPixels (ImageSurface result, RectangleI area, double tolerance, Func<int, int, double[]> expected)
	{
		ColorBgra[] pixels = result.GetReadOnlyPixelData ().ToArray ();
		for (int y = area.Top; y <= area.Bottom; y++)
			for (int x = area.Left; x <= area.Right; x++)
				Assert.That (
					GetChannels (pixels[y * result.Width + x]).Select (channel => (double) channel),
					Is.EqualTo (expected (x, y)).Within (tolerance),
					$"{x}, {y}");
	}

	/// <summary>
	/// The average of all pixels of the image with the given weights, which depend on the distances in both directions.
	/// </summary>
	private static double[] GetAverage (ColorBgra[] pixels, int width, int x, int y, Func<int, int, double> weight)
	{
		double total = 0;
		double[] sums = new double[4];
		for (int i = 0; i < pixels.Length; i++) {
			double w = weight (i % width - x, i / width - y);
			total += w;
			byte[] channels = GetChannels (pixels[i]);
			for (int channel = 0; channel < 4; channel++)
				sums[channel] += w * channels[channel];
		}
		return [.. sums.Select (sum => sum / total)];
	}

	[TestCase (1, 1)]
	[TestCase (7, 7)]
	[TestCase (50, 50)]
	[TestCase (9, 0)]
	[TestCase (0, 4)]
	public void GaussianBlur_IsExact (int radiusX, int radiusY)
	{
		using ImageSurface source = CreateImage (37, 23);
		using ImageSurface result = CairoExtensions.CreateImageSurface (Format.Argb32, 37, 23);
		RectangleI area = new (3, 2, 30, 19);

		GaussianBlur.Render (source, result, area, radiusX, radiusY, threads: 2);

		ColorBgra[] pixels = source.GetReadOnlyPixelData ().ToArray ();
		CheckPixels (result, area, 0.6, (x, y) => GetAverage (
			pixels,
			source.Width,
			x,
			y,
			(dx, dy) => Math.Max (0, radiusX + 1 - Math.Abs (dx)) * Math.Max (0, radiusY + 1 - Math.Abs (dy))));
	}

	[Test]
	public void GaussianBlur_UsesTheWholeImageInStrips ()
	{
		// Several strips are used for this width. The result must not depend on their edges.
		using ImageSurface source = CreateImage (1100, 5);
		using ImageSurface result = CairoExtensions.CreateImageSurface (Format.Argb32, 1100, 5);
		using ImageSurface part = CairoExtensions.CreateImageSurface (Format.Argb32, 1100, 5);
		RectangleI area = new (500, 0, 100, 5);

		GaussianBlur.Render (source, result, source.GetBounds (), 20, 20, threads: 4);
		GaussianBlur.Render (source, part, area, 20, 20, threads: 1);

		ColorBgra[] expected = part.GetReadOnlyPixelData ().ToArray ();
		CheckPixels (result, area, 0, (x, y) => [.. GetChannels (expected[y * 1100 + x]).Select (channel => (double) channel)]);
	}

	[TestCase (1)]
	[TestCase (6)]
	[TestCase (40)]
	public void DiscBlur_IsExact (int radius)
	{
		using ImageSurface source = CreateImage (41, 22);
		using ImageSurface result = CairoExtensions.CreateImageSurface (Format.Argb32, 41, 22);
		RectangleI area = new (2, 1, 37, 20);

		DiscBlur.Render (source, result, radius, area);

		// Colors are weighted by their opacity.
		ColorBgra[] weighted = [.. source.GetReadOnlyPixelData ().ToArray ().Select (
			color => ColorBgra.FromBgra ((byte) (color.B * color.A / 255), (byte) (color.G * color.A / 255), (byte) (color.R * color.A / 255), color.A))];

		CheckPixels (result, area, 1.1, (x, y) => GetAverage (
			weighted,
			source.Width,
			x,
			y,
			(dx, dy) => dx * dx + dy * dy <= radius * radius + radius ? 1 : 0));
	}

	[Test]
	public void OffsetBlur_IsExact ()
	{
		using ImageSurface source = CreateImage (45, 21);
		using ImageSurface result = CairoExtensions.CreateImageSurface (Format.Argb32, 45, 21);
		RectangleI area = new (0, 0, 45, 21);

		// A distance of a half pixel is the average of two pixels.
		new OffsetBlur ([new (-6, -3), PointD.Zero, new (4, 2.5)]).Render (source, result, area);

		Dictionary<PointI, double> weights = new () { [new (-6, -3)] = 1, [new (0, 0)] = 1, [new (4, 2)] = 0.5, [new (4, 3)] = 0.5 };
		ColorBgra[] pixels = source.GetReadOnlyPixelData ().ToArray ();
		CheckPixels (result, area, 0.6, (x, y) => GetAverage (pixels, source.Width, x, y, (dx, dy) => weights.GetValueOrDefault (new PointI (dx, dy))));
	}

	[TestCase (1, 50)]
	[TestCase (5, 50)]
	[TestCase (5, 0)]
	[TestCase (5, 100)]
	[TestCase (30, 20)]
	public void PercentileWindow_FindsThePercentile (int radius, int percentile)
	{
		using ImageSurface source = CreateImage (33, 24);
		using ImageSurface result = CairoExtensions.CreateImageSurface (Format.Argb32, 33, 24);
		RectangleI area = new (4, 2, 25, 20);
		ColorBgra[] colors = CircularWindow.GetStraightColors (source);

		CircularWindow.Render (new PercentileWindow (percentile), radius, colors, source, result, area);

		CheckPixels (result, area, 0, (x, y) => {

			List<ColorBgra> inside = [.. colors.Where ((_, i) => {
				int dx = i % 33 - x;
				int dy = i / 33 - y;
				return dx * dx + dy * dy <= radius * radius + radius;
			})];

			int minimum = inside.Count * percentile / 100;

			// The first value with at least this number of smaller ones
			byte[] channels = [.. Enumerable.Range (0, 4).Select (channel => {
				List<byte> sorted = [.. inside.Select (color => GetChannels (color)[channel]).Order ()];
				return minimum == 0 ? sorted[0] : (byte) Math.Min (255, sorted[minimum - 1] + 1);
			})];

			return [.. GetChannels (ColorBgra.FromBgra (channels[0], channels[1], channels[2], channels[3]).ToPremultipliedAlpha ()).Select (channel => (double) channel)];
		});
	}

	[Test]
	public void FindCandidates_ContainsTheClosestPoint ([Values] DistanceMetric metric)
	{
		Random random = new (5);
		PointD[] points = [.. Enumerable.Range (0, 200).Select (_ => new PointD (300 * random.NextDouble (), 200 * random.NextDouble ()))];
		Func<PointD, PointD, double> distance = SpatialPartition.GetDistanceCalculator (metric);
		int[] candidates = new int[points.Length];

		for (int y = 0; y < 200; y += 17) {
			for (int left = 0; left < 300; left += SpatialPartition.CandidateRowLength) {

				int count = SpatialPartition.FindCandidates (points, left, y, distance, candidates);

				for (double x = left; x < left + SpatialPartition.CandidateRowLength; x += 0.25) {
					PointD location = new (x, y + 0.75);
					int closest = Enumerable.Range (0, points.Length).MinBy (i => distance (location, points[i]));
					Assert.That (candidates.Take (count), Does.Contain (closest));
				}
			}
		}
	}
}
