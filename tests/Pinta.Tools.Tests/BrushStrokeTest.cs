using System;
using System.Linq;
using Cairo;
using NUnit.Framework;
using Pinta.Core;

namespace Pinta.Tools.Tests;

[TestFixture]
internal sealed class BrushStrokeTest
{
	[OneTimeSetUp]
	public void Initialize ()
	{
		Cairo.Module.Initialize ();
	}

	private static StrokePoint Point (double x, double y, double size = 1)
		=> new (new PointD (x, y), size);

	[Test]
	public void SmallTipCoversOnePixel ([Values] bool antialiasing, [Values (0, 0.75, 1)] double hardness)
	{
		using ImageSurface coverage = CreateCoverage (5, 5);
		new BrushTip (1, hardness, antialiasing).Stamp (coverage, new (2.5, 2.5));

		Assert.That (Get (coverage, 2, 2), Is.EqualTo (255));
		Assert.That (GetTotal (coverage), Is.EqualTo (255));
	}

	/// <summary>
	/// The covered area of a hard tip is the area of a circle.
	/// </summary>
	[TestCase (10)]
	[TestCase (31)]
	[TestCase (300)] // This tip is drawn by several threads
	public void HardTipIsCircle (int diameter)
	{
		int size = diameter + 10;
		using ImageSurface antialiased = CreateCoverage (size, size);
		using ImageSurface aliased = CreateCoverage (size, size);

		new BrushTip (diameter, 1, true).Stamp (antialiased, new (size / 2.0, size / 2.0));
		new BrushTip (diameter, 0, false).Stamp (aliased, new (size / 2.0, size / 2.0));

		double expected = Math.PI * diameter * diameter / 4;
		Assert.That (GetTotal (antialiased) / 255.0, Is.EqualTo (expected).Within (3).Percent);
		Assert.That (GetTotal (aliased) / 255.0, Is.EqualTo (expected).Within (3).Percent);
		Assert.That (aliased.GetData ().ToArray ().Distinct (), Is.EquivalentTo (new byte[] { 0, 255 }));
	}

	[Test]
	public void HardnessIsTheSolidPartOfTheRadius ()
	{
		using ImageSurface coverage = CreateCoverage (101, 101);
		new BrushTip (100, 0.5, true).Stamp (coverage, new (50.5, 50.5));

		Assert.That (Get (coverage, 50 + 24, 50), Is.EqualTo (255));
		Assert.That (Get (coverage, 50 + 38, 50), Is.EqualTo (128).Within (10));
		Assert.That (Get (coverage, 50 + 49, 50), Is.LessThan (10));

		// The tip becomes softer towards the edge.
		for (int x = 51; x < 100; x++)
			Assert.That (Get (coverage, x, 50), Is.LessThanOrEqualTo (Get (coverage, x - 1, 50)));
	}

	[Test]
	public void TipsHaveTheChosenDistance ()
	{
		using ImageSurface coverage = CreateCoverage (100, 11);
		BrushStroke stroke = new (coverage, new BrushTip (4, 1, false), spacing: 2.5);

		stroke.MoveTo (Point (5.5, 5.5));
		stroke.MoveTo (Point (95.5, 5.5));

		// The distance is 10 pixels, so there is a gap between the tips.
		for (int x = 5; x <= 95; x += 10)
			Assert.That (Get (coverage, x, 5), Is.EqualTo (255), $"Tip at {x}");
		for (int x = 10; x < 95; x += 10)
			Assert.That (Get (coverage, x, 5), Is.EqualTo (0), $"Gap at {x}");
	}

	/// <summary>
	/// The result does not depend on the number of mouse events.
	/// </summary>
	[TestCase (0.7)]
	[TestCase (0.15)]
	public void ManySmallMovementsAreTheSameAsOne (double spacing)
	{
		using ImageSurface expected = CreateCoverage (120, 60);
		using ImageSurface actual = CreateCoverage (120, 60);
		BrushTip tip = new (9, 0.4, true);

		PointD start = new (10, 10);
		PointD end = new (110, 50);

		BrushStroke oneMovement = new (expected, tip, spacing);
		oneMovement.MoveTo (Point (start.X, start.Y));
		oneMovement.MoveTo (Point (end.X, end.Y));

		BrushStroke manyMovements = new (actual, tip, spacing);
		for (int i = 0; i <= 80; i++)
			manyMovements.MoveTo (Point (start.X + (end.X - start.X) * i / 80, start.Y + (end.Y - start.Y) * i / 80));

		// The position of the last tip can be affected by rounding, so it is not compared.
		for (int y = 0; y < 60; y++)
			for (int x = 0; x < 100; x++)
				Assert.That (Get (actual, x, y), Is.EqualTo (Get (expected, x, y)).Within (2), $"{x}, {y}");
	}

	/// <summary>
	/// With a low spacing, the single tips are not visible. All points on a horizontal line have the same value.
	/// </summary>
	[Test]
	public void LowSpacingIsContinuous ()
	{
		using ImageSurface coverage = CreateCoverage (200, 41);
		BrushStroke stroke = new (coverage, new BrushTip (40, 0, true), 0.25);
		stroke.MoveTo (Point (30, 20.5));
		stroke.MoveTo (Point (170, 20.5));

		for (int y = 0; y < 41; y++)
			for (int x = 31; x < 170; x++)
				Assert.That (Get (coverage, x, y), Is.EqualTo (Get (coverage, 30, y)));
	}

	[Test]
	public void ReturnedAreaContainsAllChanges ()
	{
		using ImageSurface coverage = CreateCoverage (80, 80);
		BrushStroke stroke = new (coverage, new BrushTip (15, 0.2, true), 0.15);

		RectangleI area = stroke.MoveTo (Point (-3, 20)).Union (stroke.MoveTo (Point (40, 85)));

		for (int y = 0; y < 80; y++) {
			for (int x = 0; x < 80; x++) {
				bool isInside = x >= area.X && x < area.X + area.Width && y >= area.Y && y < area.Y + area.Height;
				if (!isInside)
					Assert.That (Get (coverage, x, y), Is.EqualTo (0));
			}
		}

		Assert.That (GetTotal (coverage), Is.GreaterThan (0));
	}

	[Test]
	public void StrokeOutsideOfTheImageIsIgnored ()
	{
		using ImageSurface coverage = CreateCoverage (20, 20);
		BrushStroke stroke = new (coverage, new BrushTip (5, 1, true), 0.15);

		Assert.That (stroke.MoveTo (Point (-50, -50)).IsEmpty);
		Assert.That (stroke.MoveTo (Point (-50, 200)).IsEmpty);
		Assert.That (GetTotal (coverage), Is.EqualTo (0));
	}

	private static ImageSurface CreateCoverage (int width, int height)
		=> new (Format.A8, width, height);

	private static byte Get (ImageSurface coverage, int x, int y)
		=> coverage.GetData ()[y * coverage.Stride + x];

	private static long GetTotal (ImageSurface coverage)
	{
		long total = 0;
		for (int y = 0; y < coverage.Height; y++)
			for (int x = 0; x < coverage.Width; x++)
				total += Get (coverage, x, y);
		return total;
	}

	/// <summary>
	/// The width of the stroke follows the pressure of a pen.
	/// </summary>
	[Test]
	public void SizeChangesTheWidth ([Values (0.1, 0.8)] double spacing)
	{
		using ImageSurface coverage = CreateCoverage (220, 41);
		BrushStroke stroke = new (coverage, new BrushTip (30, 1, true), spacing);
		stroke.MoveTo (Point (10, 20.5, 0));
		stroke.MoveTo (Point (210, 20.5, 1));

		int GetWidth (int x) => Enumerable.Range (0, 41).Count (y => Get (coverage, x, y) > 127);

		if (spacing == 0.1) {
			Assert.That (GetWidth (60), Is.EqualTo (7.5).Within (1.5));
			Assert.That (GetWidth (110), Is.EqualTo (15).Within (1.5));
		}

		Assert.That (Enumerable.Range (150, 50).Max (GetWidth), Is.InRange (22, 30));
		Assert.That (Enumerable.Range (10, 40).Max (GetWidth), Is.LessThan (9));
	}

	private static SmoothBrushStroke CreateSmoothStroke (ImageSurface coverage, BrushTip tip, double spacing = 0.15, double minimumDistance = 4)
		=> new (coverage, new BrushStroke (coverage, tip, spacing), minimumDistance);

	[Test]
	public void SmoothStrokeKeepsStraightLines ([Values (0.15, 0.6)] double spacing)
	{
		using ImageSurface expected = CreateCoverage (120, 60);
		using ImageSurface actual = CreateCoverage (120, 60);
		BrushTip tip = new (9, 0.4, true);

		BrushStroke stroke = new (expected, tip, spacing);
		SmoothBrushStroke smoothStroke = CreateSmoothStroke (actual, tip, spacing);

		for (int i = 0; i <= 50; i++) {
			stroke.MoveTo (Point (10 + 2 * i, 10 + 0.8 * i));
			smoothStroke.MoveTo (Point (10 + 2 * i, 10 + 0.8 * i));
		}

		for (int y = 0; y < 60; y++)
			for (int x = 0; x < 120; x++)
				Assert.That (Get (actual, x, y), Is.EqualTo (Get (expected, x, y)).Within (4), $"{x}, {y}");
	}

	/// <summary>
	/// A few points on a circle result in a line that looks like the circle, and not like a polygon.
	/// </summary>
	[Test]
	public void SmoothStrokeIsRound ()
	{
		const int COUNT = 10;
		const double RADIUS = 60;

		StrokePoint GetPoint (int i) => Point (RADIUS * Math.Cos (2 * Math.PI * i / COUNT), RADIUS * Math.Sin (2 * Math.PI * i / COUNT));

		for (int i = 0; i < COUNT; i++)
			foreach (StrokePoint point in SmoothBrushStroke.CreateCurve (GetPoint (i - 1), GetPoint (i), GetPoint (i + 1), GetPoint (i + 2)))
				Assert.That (point.Position.Distance (PointD.Zero), Is.EqualTo (RADIUS).Within (0.4)); // The sides of a polygon would be 2.9 pixels closer to the center.
	}

	/// <summary>
	/// The provisional end of the stroke must neither be missing nor leave traces.
	/// </summary>
	[Test]
	public void SmoothStrokeReachesThePointer ([Values (0.15, 0.6)] double spacing)
	{
		using ImageSurface coverage = CreateCoverage (200, 200);
		BrushTip tip = new (3, 1, true);
		SmoothBrushStroke stroke = CreateSmoothStroke (coverage, tip, spacing);
		Random random = new (1);
		System.Collections.Generic.List<StrokePoint> points = [];

		for (int i = 0; i < 60; i++) {
			StrokePoint point = Point (random.Next (5, 195) + 0.5, random.Next (5, 195) + 0.5);
			points.Add (point);
			RectangleI area = stroke.MoveTo (point);

			if (spacing == 0.15) {
				Assert.That (Get (coverage, (int) point.Position.X, (int) point.Position.Y), Is.EqualTo (255));
				Assert.That (area.Contains ((int) point.Position.X, (int) point.Position.Y));
			}
		}

		// The same stroke when all points are already known
		using ImageSurface expected = CreateCoverage (200, 200);
		BrushStroke exact = new (expected, tip, spacing);
		exact.MoveTo (points[0]);
		for (int i = 1; i < points.Count; i++)
			foreach (StrokePoint point in SmoothBrushStroke.CreateCurve (i > 1 ? points[i - 2] : null, points[i - 1], points[i], i + 1 < points.Count ? points[i + 1] : null))
				exact.MoveTo (point);

		Assert.That (coverage.GetData ().SequenceEqual (expected.GetData ()));
	}

	/// <summary>
	/// The hand moves up and down by one pixel, which is not visible in the result.
	/// </summary>
	[Test]
	public void SmoothStrokeIgnoresSmallMovements ()
	{
		using ImageSurface coverage = CreateCoverage (200, 40);
		SmoothBrushStroke stroke = CreateSmoothStroke (coverage, new BrushTip (5, 1, true), minimumDistance: 4);

		for (int x = 10; x <= 190; x++)
			stroke.MoveTo (Point (x + 0.5, 20.5 + x % 2));

		for (int y = 0; y < 40; y++)
			for (int x = 15; x < 180; x++)
				Assert.That (Get (coverage, x, y), Is.EqualTo (y is >= 18 and <= 22 ? 255 : 0), $"{x}, {y}");
	}
}
