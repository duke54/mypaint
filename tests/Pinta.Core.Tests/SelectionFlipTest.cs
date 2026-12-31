using System;
using System.Collections.Generic;
using System.Linq;
using Cairo;
using ClipperLib;
using NUnit.Framework;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class SelectionFlipTest
{
	private const int WIDTH = 24;
	private const int HEIGHT = 12;

	[OneTimeSetUp]
	public void Init ()
	{
		Module.Initialize ();
	}

	/// <summary>
	/// Every pixel has a different color.
	/// </summary>
	private static ColorBgra GetPixel (int x, int y)
		=> ColorBgra.FromBgra ((byte) (x * 10), (byte) (y * 20), (byte) (x + y), 255);

	private static ImageSurface CreateImage ()
	{
		ImageSurface surface = CairoExtensions.CreateImageSurface (Format.Argb32, WIDTH, HEIGHT);
		Span<ColorBgra> data = surface.GetPixelData ();

		for (int y = 0; y < HEIGHT; y++)
			for (int x = 0; x < WIDTH; x++)
				data[y * WIDTH + x] = GetPixel (x, y);

		surface.MarkDirty ();
		return surface;
	}

	private static DocumentSelection CreateSelection (params IEnumerable<RectangleD> rectangles)
	{
		DocumentSelection result = new ();

		foreach (RectangleD rectangle in rectangles) {
			DocumentSelection part = new ();
			part.CreateRectangleSelection (rectangle);
			result.SelectionPolygons.AddRange (part.SelectionPolygons);
		}

		result.HandleBounds = rectangles.Last ();
		result.MarkDirty ();
		return result;
	}

	/// <returns>The selected pixels, one line of text for each row.</returns>
	private static string[] GetSelectedPixels (DocumentSelection selection)
	{
		using ImageSurface surface = CairoExtensions.CreateImageSurface (Format.Argb32, WIDTH, HEIGHT);

		using (Context g = new (surface)) {
			selection.Clip (g);
			g.Paint ();
		}

		surface.Flush ();
		ColorBgra[] data = surface.GetReadOnlyPixelData ().ToArray ();
		return [.. data.Chunk (WIDTH).Select (row => string.Concat (row.Select (p => p.A > 127 ? '#' : '.')))];
	}

	private static ColorBgra[] Flip (DocumentSelection selection, bool isHorizontal, SelectionFlipScope scope, out DocumentSelection result)
	{
		using ImageSurface image = CreateImage ();
		SelectionFlip flip = new (selection, isHorizontal, scope);
		flip.Apply (image);
		result = flip.Selection;
		return image.GetReadOnlyPixelData ().ToArray ();
	}

	[TestCase (SelectionFlipScope.Global)]
	[TestCase (SelectionFlipScope.Local)]
	public void SingleAreaIsMirroredAcrossItsCenter (SelectionFlipScope scope)
	{
		DocumentSelection selection = CreateSelection (new RectangleD (3, 2, 7, 5));

		ColorBgra[] horizontal = Flip (selection, true, scope, out DocumentSelection horizontal_selection);
		ColorBgra[] vertical = Flip (selection, false, scope, out DocumentSelection vertical_selection);

		for (int y = 0; y < HEIGHT; y++) {
			for (int x = 0; x < WIDTH; x++) {
				bool is_inside = x is >= 3 and < 10 && y is >= 2 and < 7;
				Assert.That (horizontal[y * WIDTH + x], Is.EqualTo (is_inside ? GetPixel (12 - x, y) : GetPixel (x, y)));
				Assert.That (vertical[y * WIDTH + x], Is.EqualTo (is_inside ? GetPixel (x, 8 - y) : GetPixel (x, y)));
			}
		}

		Assert.That (GetSelectedPixels (horizontal_selection), Is.EqualTo (GetSelectedPixels (selection)));
		Assert.That (GetSelectedPixels (vertical_selection), Is.EqualTo (GetSelectedPixels (selection)));
		Assert.That (horizontal_selection.HandleBounds, Is.EqualTo (selection.HandleBounds));
	}

	[Test]
	public void GlobalFlipExchangesAreas ()
	{
		DocumentSelection selection = CreateSelection (new RectangleD (2, 1, 4, 3), new RectangleD (12, 5, 8, 4));

		ColorBgra[] pixels = Flip (selection, true, SelectionFlipScope.Global, out DocumentSelection result);

		// The common axis is at 11.
		Assert.That (
			GetSelectedPixels (result),
			Is.EqualTo (GetSelectedPixels (CreateSelection (new RectangleD (16, 1, 4, 3), new RectangleD (2, 5, 8, 4)))));

		Assert.That (result.HandleBounds, Is.EqualTo (new RectangleD (2, 5, 8, 4)));

		Assert.That (pixels[2 * WIDTH + 17], Is.EqualTo (GetPixel (4, 2)));
		Assert.That (pixels[6 * WIDTH + 3], Is.EqualTo (GetPixel (18, 6)));

		// The original places are empty, and other pixels are unchanged.
		Assert.That (pixels[2 * WIDTH + 4], Is.EqualTo (ColorBgra.Transparent));
		Assert.That (pixels[6 * WIDTH + 18], Is.EqualTo (ColorBgra.Transparent));
		Assert.That (pixels[2 * WIDTH + 10], Is.EqualTo (GetPixel (10, 2)));
	}

	[Test]
	public void LocalFlipKeepsPlacesOfAreas ()
	{
		DocumentSelection selection = CreateSelection (new RectangleD (2, 1, 4, 3), new RectangleD (12, 5, 8, 4));

		ColorBgra[] pixels = Flip (selection, true, SelectionFlipScope.Local, out DocumentSelection result);

		Assert.That (GetSelectedPixels (result), Is.EqualTo (GetSelectedPixels (selection)));
		Assert.That (result.HandleBounds, Is.EqualTo (selection.HandleBounds));
		Assert.That (pixels[2 * WIDTH + 2], Is.EqualTo (GetPixel (5, 2)));
		Assert.That (pixels[6 * WIDTH + 12], Is.EqualTo (GetPixel (19, 6)));
		Assert.That (pixels[6 * WIDTH + 13], Is.EqualTo (GetPixel (18, 6)));
	}

	/// <summary>
	/// A hole belongs to the area around it, but an area inside of the hole is separate.
	/// </summary>
	[Test]
	public void HolesAreMirroredWithTheirArea ()
	{
		DocumentSelection selection = CreateSelection (
			new RectangleD (1, 1, 20, 10),
			new RectangleD (2, 2, 9, 8),
			new RectangleD (4, 3, 4, 2));

		Flip (selection, true, SelectionFlipScope.Local, out DocumentSelection result);

		// The outer area has its axis at 11, so that the hole moves to 11-20. The inner area stays,
		// but it is now covered by the outer area.
		Assert.That (
			GetSelectedPixels (result),
			Is.EqualTo (GetSelectedPixels (CreateSelection (new RectangleD (1, 1, 20, 10), new RectangleD (11, 2, 9, 8)))));
	}

	[Test]
	public void FlippingTwiceRestoresTheImage ()
	{
		using ImageSurface image = CreateImage ();
		ColorBgra[] original = image.GetReadOnlyPixelData ().ToArray ();

		// Not all positions are whole numbers.
		DocumentSelection selection = new () {
			SelectionPolygons = [[
				DocumentSelection.CreatePolygonPoint (3.25, 2),
				DocumentSelection.CreatePolygonPoint (15.75, 3.5),
				DocumentSelection.CreatePolygonPoint (9, 10.25)]],
		};

		foreach (bool is_horizontal in new[] { true, false }) {
			SelectionFlip first = new (selection, is_horizontal, SelectionFlipScope.Global);
			SelectionFlip second = new (first.Selection, is_horizontal, SelectionFlipScope.Global);

			Assert.That (GetSelectedPixels (first.Selection), Is.Not.EqualTo (GetSelectedPixels (selection)));
			Assert.That (
				second.Selection.SelectionPolygons.Single ().OrderBy (p => p.X),
				Is.EqualTo (selection.SelectionPolygons.Single ().OrderBy (p => p.X)).Using<IntPoint> ((a, b) => a.X == b.X && a.Y == b.Y));
		}
	}

	/// <summary>
	/// The smooth edges must not become transparent.
	/// </summary>
	[Test]
	public void EdgesStayOpaque ()
	{
		DocumentSelection selection = new ();
		selection.CreateEllipseSelection (new RectangleD (2, 1, 15, 9));

		ColorBgra[] pixels = Flip (selection, true, SelectionFlipScope.Global, out _);

		Assert.That (pixels.Min (p => p.A), Is.GreaterThanOrEqualTo (250));
	}

	[Test]
	public void EmptySelectionIsIgnored ()
	{
		using ImageSurface image = CreateImage ();
		SelectionFlip flip = new (new DocumentSelection (), true, SelectionFlipScope.Local);
		flip.Apply (image);

		Assert.That (flip.Selection.SelectionPolygons, Is.Empty);
	}
}
