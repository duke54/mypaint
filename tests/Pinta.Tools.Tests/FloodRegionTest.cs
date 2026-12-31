using System;
using System.Linq;
using Cairo;
using NUnit.Framework;
using Pinta.Core;

namespace Pinta.Tools.Tests;

[TestFixture]
internal sealed class FloodRegionTest
{
	[OneTimeSetUp]
	public void Init ()
	{
		Module.Initialize ();
	}

	private static readonly string[] rows = [
		"AAB..",
		"A.BAA",
		"BBBAA",
	];

	private static ImageSurface CreateImage ()
	{
		ImageSurface result = CairoExtensions.CreateImageSurface (Format.Argb32, 5, 3);
		Span<ColorBgra> pixels = result.GetPixelData ();
		for (int i = 0; i < pixels.Length; i++)
			pixels[i] = rows[i / 5][i % 5] switch {
				'A' => ColorBgra.FromBgr (100, 100, 100),
				'B' => ColorBgra.FromBgr (120, 120, 120),
				_ => ColorBgra.FromBgr (0, 0, 250),
			};
		result.MarkDirty ();
		return result;
	}

	private static string FindPixels (FloodRegion region, RectangleI? limit, out RectangleI area)
	{
		using ImageSurface image = CreateImage ();
		BitMask pixels = region.FindPixels (image, limit, out area);
		return string.Join (',', Enumerable.Range (0, 3).Select (y => string.Concat (Enumerable.Range (0, 5).Select (x => pixels[x, y] ? 'X' : '.'))));
	}

	private static readonly FloodRegion region = new () {
		Origin = new PointI (0, 0),
		IsContiguous = true,
		Tolerance = 0,
		UsesImage = false,
	};

	[Test]
	public void ConnectedPixels ()
	{
		Assert.That (FindPixels (region, null, out RectangleI area), Is.EqualTo ("XX...,X....,....."));
		Assert.That (area, Is.EqualTo (new RectangleI (0, 0, 2, 2)));
	}

	[Test]
	public void WholeSurface ()
	{
		Assert.That (FindPixels (region with { IsContiguous = false }, null, out RectangleI area), Is.EqualTo ("XX...,X..XX,...XX"));
		Assert.That (area, Is.EqualTo (new RectangleI (0, 0, 5, 3)));
	}

	[Test]
	public void ToleranceAddsSimilarColors ()
	{
		Assert.That (FindPixels (region with { Tolerance = 50 }, null, out _), Is.EqualTo ("XXX..,X.XXX,XXXXX"));
		Assert.That (FindPixels (region with { Tolerance = 100 }, null, out _), Is.EqualTo ("XXXXX,XXXXX,XXXXX"));
	}

	[Test]
	public void OriginCanBeMoved ()
	{
		Assert.That (FindPixels (region with { Origin = new PointI (4, 0) }, null, out _), Is.EqualTo ("...XX,.....,....."));
	}

	[Test]
	public void SelectionLimitsTheRegion ()
	{
		Assert.That (FindPixels (region with { IsContiguous = false }, new RectangleI (1, 0, 3, 3), out _), Is.EqualTo (".X...,...X.,...X."));
	}
}
