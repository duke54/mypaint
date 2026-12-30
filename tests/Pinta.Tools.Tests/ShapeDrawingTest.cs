using System;
using System.Linq;
using Cairo;
using NUnit.Framework;
using Pinta.Core;

namespace Pinta.Tools.Tests;

[TestFixture]
internal sealed class ShapeDrawingTest
{
	private const double TOLERANCE = 1e-6;

	[OneTimeSetUp]
	public void Init ()
	{
		Module.Initialize ();
	}

	private static void AssertPoint (PointD actual, double x, double y)
	{
		Assert.That (actual.X, Is.EqualTo (x).Within (TOLERANCE));
		Assert.That (actual.Y, Is.EqualTo (y).Within (TOLERANCE));
	}

	private static void AssertBox (ShapeBox actual, double left, double top, double width, double height)
	{
		AssertPoint (actual.Center, left + width / 2, top + height / 2);
		Assert.That (actual.Width, Is.EqualTo (width).Within (TOLERANCE));
		Assert.That (actual.Height, Is.EqualTo (height).Within (TOLERANCE));
	}

	[Test]
	public void CreateBox ()
	{
		AssertBox (ShapeBox.FromPoints (new (10, 20), new (40, 30)), 10, 20, 30, 10);
		AssertBox (ShapeBox.FromPoints (new (40, 30), new (10, 20)), 10, 20, 30, 10);
		AssertBox (ShapeBox.FromPoints (new (10, 20), new (40, 30), aspectRatio: 1), 10, 20, 30, 30);
		AssertBox (ShapeBox.FromPoints (new (10, 20), new (40, 30), aspectRatio: 2), 10, 20, 30, 15);
		AssertBox (ShapeBox.FromPoints (new (10, 20), new (0, -40), aspectRatio: 2), -110, -40, 120, 60);
		AssertBox (ShapeBox.FromPoints (new (10, 20), new (40, 30), isCentered: true), -20, 10, 60, 20);
	}

	[Test]
	public void ResizeBox ()
	{
		ShapeBox box = ShapeBox.FromPoints (new (10, 10), new (50, 30));

		AssertBox (box.Resize (1, 0, new (70, 99), null, false), 10, 10, 60, 20);
		AssertBox (box.Resize (0, -1, new (99, 0), null, false), 10, 0, 40, 30);
		AssertBox (box.Resize (-1, -1, new (0, 5), null, false), 0, 5, 50, 25);
		AssertBox (box.Resize (1, 0, new (70, 99), null, true), -10, 10, 80, 20);

		// The proportions are kept.
		AssertBox (box.Resize (1, 1, new (90, 31), 2, false), 10, 10, 80, 40);
		AssertBox (box.Resize (1, 0, new (90, 31), 2, false), 10, 0, 80, 40);

		// The left side is dragged beyond the right side.
		ShapeBox mirrored = box.Resize (-1, 0, new (60, 0), null, false);
		Assert.That (mirrored.Width, Is.EqualTo (-10).Within (TOLERANCE));
		AssertPoint (mirrored.Center, 55, 20);
	}

	[Test]
	public void ResizeRotatedBox ()
	{
		ShapeBox box = new (new (100, 100), 40, 20, Math.PI / 2);

		// After a quarter turn, the right side is at the bottom.
		AssertPoint (box.GetHandlePosition (1, 0), 100, 120);
		AssertPoint (box.GetHandlePosition (-1, -1), 110, 80);

		ShapeBox resized = box.Resize (1, 0, new (100, 140), null, false);

		Assert.That (resized.Width, Is.EqualTo (60).Within (TOLERANCE));
		Assert.That (resized.Height, Is.EqualTo (20).Within (TOLERANCE));
		AssertPoint (resized.GetHandlePosition (-1, 0), 100, 80);

		Assert.That (box.Contains (new (100, 119)), Is.True);
		Assert.That (box.Contains (new (119, 100)), Is.False);
	}

	private static ShapeDrawing CreateDrawing (string shape, ShapeFillStyle style, int lineWidth) => new () {
		Shape = BuiltInShapes.All.Single (s => s.Id == shape),
		Box = ShapeBox.FromPoints (new (10, 10), new (30, 20)),
		Style = style,
		OutlineColor = new (1, 0, 0),
		FillColor = new (0, 0, 1),
		FillPattern = null,
		HasSwappedColors = false,
		LineWidth = lineWidth,
		DashPattern = "-",
		CornerSize = 0,
		UseAntialiasing = true,
		BlendMode = BlendMode.Normal,
	};

	private static ImageSurface Draw (ShapeDrawing drawing)
	{
		ImageSurface surface = CairoExtensions.CreateImageSurface (Format.Argb32, 40, 40);
		using Context g = new (surface);
		drawing.Draw (g, drawing.CreatePath ());
		return surface;
	}

	private static readonly ColorBgra red = ColorBgra.FromBgra (0, 0, 255, 255);
	private static readonly ColorBgra blue = ColorBgra.FromBgra (255, 0, 0, 255);

	[Test]
	public void ThinOutlineIsSharp ()
	{
		using ImageSurface surface = Draw (CreateDrawing ("rectangle", ShapeFillStyle.FillAndOutline, 1));
		ReadOnlySpan<ColorBgra> pixels = surface.GetReadOnlyPixelData ();

		for (int y = 0; y < 40; y++) {
			for (int x = 0; x < 40; x++) {

				bool isInside = x is > 10 and < 30 && y is > 10 and < 20;
				bool isOutside = x is < 10 or > 30 || y is < 10 or > 20;

				Assert.That (
					pixels[y * 40 + x],
					Is.EqualTo (isInside ? blue : isOutside ? ColorBgra.Transparent : red),
					$"{x}, {y}");
			}
		}
	}

	[Test]
	public void FilledShapeUsesTheOutlineColor ()
	{
		using ImageSurface surface = Draw (CreateDrawing ("rectangle", ShapeFillStyle.Fill, 5));
		ReadOnlySpan<ColorBgra> pixels = surface.GetReadOnlyPixelData ();

		int count = 0;

		foreach (ColorBgra pixel in pixels) {
			if (pixel == ColorBgra.Transparent)
				continue;
			Assert.That (pixel, Is.EqualTo (red));
			count++;
		}

		Assert.That (count, Is.EqualTo (20 * 10));
	}

	[Test]
	public void AreaContainsAllPixels ([Values (0, 0.7)] double angle, [Values (1, 6)] int lineWidth)
	{
		foreach (ShapeDefinition shape in BuiltInShapes.All) {

			ShapeDrawing drawing = CreateDrawing (shape.Id, ShapeFillStyle.FillAndOutline, lineWidth);
			drawing = drawing with { Box = drawing.Box with { Angle = angle, Width = -drawing.Box.Width } };

			RectangleI area = drawing.GetArea (drawing.CreatePath ());

			using ImageSurface surface = Draw (drawing);
			ReadOnlySpan<ColorBgra> pixels = surface.GetReadOnlyPixelData ();

			for (int i = 0; i < pixels.Length; i++)
				if (pixels[i].A != 0)
					Assert.That (area.Contains (i % 40, i / 40), Is.True, $"{shape.Id}: {i % 40}, {i / 40}");
		}
	}

	/// <summary>
	/// The pattern of the area starts with the color of the area, and the pattern of the outline with the color of the outline.
	/// </summary>
	[Test]
	public void PatternUsesBothColors ()
	{
		ShapeDrawing drawing = CreateDrawing ("rectangle", ShapeFillStyle.FillAndOutline, 4) with { FillPattern = HatchPattern.NarrowVertical };
		using ImageSurface image = Draw (drawing);

		Assert.That (image.GetColorBgra (new PointI (20, 15)), Is.EqualTo (blue));
		Assert.That (image.GetColorBgra (new PointI (21, 15)), Is.EqualTo (red));
		Assert.That (image.GetColorBgra (new PointI (20, 10)), Is.EqualTo (red));
		Assert.That (image.GetColorBgra (new PointI (21, 10)), Is.EqualTo (blue));
	}
}
