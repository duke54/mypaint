using System;
using System.Linq;
using Cairo;
using NUnit.Framework;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class HatchPatternTest
{
	private static readonly Color red = new (1, 0, 0);
	private static readonly Color blue = new (0, 0, 1);

	[OneTimeSetUp]
	public void Init ()
	{
		Cairo.Module.Initialize ();
	}

	private static ColorBgra[] Paint (ToolFill fill, int size, PointI offset)
	{
		using ImageSurface surface = CairoExtensions.CreateImageSurface (Format.Argb32, size, size);
		using (Context g = new (surface)) {
			g.Translate (-offset.X, -offset.Y);
			fill.SetAsSource (g);
			g.Paint ();
		}
		return surface.GetReadOnlyPixelData ().ToArray ();
	}

	[Test]
	public void AllPatternsAreDifferent ()
	{
		string[] images = Enum.GetValues<HatchPattern> ()
			.Select (pattern => string.Join (' ', Paint (new (red, blue, pattern), 8, PointI.Zero).Select (color => color.BGRA)))
			.ToArray ();
		Assert.That (images.Distinct ().Count (), Is.EqualTo (53));

		string[] labels = HatchPatternExtensions.Choices.Select (HatchPatternExtensions.GetLabel).ToArray ();
		Assert.That (labels.Distinct ().Count (), Is.EqualTo (54));
	}

	[Test]
	public void PatternsUseBothColors ([Values] HatchPattern pattern)
	{
		ColorBgra[] pixels = Paint (new (red, blue, pattern), 8, PointI.Zero);
		Assert.That (pixels, Does.Contain (ColorBgra.Red));
		Assert.That (pixels, Does.Contain (ColorBgra.Blue));
	}

	[TestCase (HatchPattern.Percent05, 5)]
	[TestCase (HatchPattern.Percent25, 25)]
	[TestCase (HatchPattern.Percent50, 50)]
	[TestCase (HatchPattern.Percent75, 75)]
	[TestCase (HatchPattern.Percent90, 90)]
	public void PercentagesDescribeTheFirstColor (HatchPattern pattern, int percent)
	{
		ColorBgra[] pixels = Paint (new (red, blue, pattern), 8, PointI.Zero);
		Assert.That (100d * pixels.Count (color => color == ColorBgra.Red) / pixels.Length, Is.EqualTo (percent).Within (3));
	}

	/// <summary>
	/// A stroke is drawn in many parts, which must not have visible borders.
	/// </summary>
	[Test]
	public void PatternDependsOnThePositionInTheImage ()
	{
		ToolFill fill = new (red, blue, HatchPattern.DiagonalBrick);
		ColorBgra[] whole = Paint (fill, 40, PointI.Zero);
		ColorBgra[] part = Paint (fill, 10, new PointI (13, 21));

		for (int y = 0; y < 10; y++)
			for (int x = 0; x < 10; x++)
				Assert.That (part[y * 10 + x], Is.EqualTo (whole[(y + 21) * 40 + x + 13]));
	}

	[Test]
	public void ColorsCanBeTransparent ()
	{
		ToolFill fill = new (new Color (1, 0, 0, 0.2), new Color (0, 0, 0, 0), HatchPattern.NarrowVertical);
		ColorBgra[] pixels = Paint (fill, 4, PointI.Zero);
		Assert.That (pixels[0], Is.EqualTo (ColorBgra.FromBgra (0, 0, 51, 51)));
		Assert.That (pixels[1], Is.EqualTo (ColorBgra.Zero));
	}

	[Test]
	public void ColorsAreFillsWithoutPattern ()
	{
		ToolFill fill = red;
		Assert.That (Paint (fill, 4, PointI.Zero), Is.All.EqualTo (ColorBgra.Red));
	}
}
