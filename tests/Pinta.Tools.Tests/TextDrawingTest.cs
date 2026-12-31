using System;
using System.Linq;
using Cairo;
using NUnit.Framework;
using Pinta.Core;

namespace Pinta.Tools.Tests;

[TestFixture]
internal sealed class TextDrawingTest
{
	private const int WIDTH = 300;
	private const int HEIGHT = 120;

	private static readonly Color red = new (1, 0, 0);
	private static readonly Color blue = new (0, 0, 1);

	[OneTimeSetUp]
	public void Init ()
	{
		Cairo.Module.Initialize ();
		PangoCairo.Module.Initialize ();
	}

	private static TextDrawing CreateDrawing (params (string Text, Color Color)[] parts) => new () {
		Content = TextContent.Create (parts.Select (part => new TextRun (part.Text, TextFormat.Default with { FontSize = 24, Color = part.Color }))),
		Position = new (100, 20),
		Alignment = TextAlignment.Left,
		Style = TextStyle.Normal,
		OutlineWidth = 3,
		SecondaryColor = new (0, 1, 0),
		FillPattern = null,
		UseAntialiasing = false,
		BlendMode = null,
		Clip = null,
	};

	private static ImageSurface Draw (TextDrawing drawing, out RectangleI area)
	{
		ImageSurface surface = CairoExtensions.CreateImageSurface (Format.Argb32, WIDTH, HEIGHT);
		using Context g = new (surface);
		LayerObjectImage image = drawing.CreateImage ();
		image.Draw (g);
		area = image.Area;
		return surface;
	}

	private static int Count (ImageSurface surface, Color color, int left = 0, int right = WIDTH)
	{
		ColorBgra expected = color.ToColorBgra ();
		ReadOnlySpan<ColorBgra> pixels = surface.GetReadOnlyPixelData ();
		int result = 0;

		for (int i = 0; i < pixels.Length; i++)
			if (pixels[i] == expected && i % WIDTH >= left && i % WIDTH < right)
				result++;

		return result;
	}

	[Test]
	public void PartsHaveTheirOwnColors ([Values] TextStyle style, [Values (null, HatchPattern.Percent50)] HatchPattern? pattern)
	{
		TextDrawing drawing = CreateDrawing (("HH", red), ("HH", blue)) with { Style = style, FillPattern = pattern };
		using ImageSurface surface = Draw (drawing, out _);

		TextLayout layout = drawing.CreateLayout ();
		int middle = drawing.Position.X + layout.GetRangeRectangle (0, 2).Width;

		Assert.That (Count (surface, red, right: middle), Is.GreaterThan (20));
		Assert.That (Count (surface, blue, left: middle), Is.GreaterThan (20));

		// The outline of a character can only reach a few pixels into the next one.
		int tolerance = drawing.HasOutline ? drawing.OutlineWidth : 1;
		Assert.That (Count (surface, red, left: middle + tolerance), Is.Zero);
		Assert.That (Count (surface, blue, right: middle - tolerance), Is.Zero);
	}

	[Test]
	public void AreaContainsAllPixels ([Values] TextStyle style, [Values] TextAlignment alignment, [Values] bool antialiasing)
	{
		TextDrawing drawing = CreateDrawing (("fjord\n", red), ("f", blue)) with {
			Style = style,
			Alignment = alignment,
			UseAntialiasing = antialiasing,
			OutlineWidth = 9,
			Position = new (150, 20),
		};

		using ImageSurface surface = Draw (drawing, out RectangleI area);
		ReadOnlySpan<ColorBgra> pixels = surface.GetReadOnlyPixelData ();

		for (int i = 0; i < pixels.Length; i++)
			if (pixels[i].A != 0)
				Assert.That (area.Contains (i % WIDTH, i / WIDTH), Is.True, $"{i % WIDTH}, {i / WIDTH}");
	}

	[Test]
	public void AlignmentRefersToThePosition ()
	{
		TextDrawing drawing = CreateDrawing (("wide line\nx", red));
		int width = drawing.CreateLayout ().Bounds.Width;

		Assert.That (drawing.CreateLayout ().Bounds.X, Is.Zero);
		Assert.That ((drawing with { Alignment = TextAlignment.Center }).CreateLayout ().Bounds.X, Is.EqualTo (-width / 2));
		Assert.That ((drawing with { Alignment = TextAlignment.Right }).CreateLayout ().Bounds.X, Is.EqualTo (-width));

		// The short line is at the right side.
		RectangleI cursor = (drawing with { Alignment = TextAlignment.Right }).CreateLayout ().GetCursorRectangle (11);
		Assert.That (cursor.X, Is.EqualTo (0).Within (1));
	}

	[Test]
	public void PointsAreConvertedToBytes ()
	{
		TextLayout layout = CreateDrawing (("éé\néb", red)).CreateLayout ();

		foreach (int index in new[] { 0, 2, 4, 5, 7, 8 }) {
			RectangleI cursor = layout.GetCursorRectangle (index);
			Assert.That (layout.PointToIndex (new PointI (cursor.X + 1, cursor.Y + cursor.Height / 2)), Is.EqualTo (index));
		}
	}

	[Test]
	public void LayerIsNamedAfterTheText ()
	{
		Assert.That (CreateDrawing (("Hello\n  World ", red)).LayerName, Is.EqualTo ("Hello World"));
		Assert.That (CreateDrawing (("abcdefghijklmnopqrstuvwxyz", red)).LayerName, Is.EqualTo ("abcdefghijklmnopqrstuvwx…"));
	}
}
