using System;
using System.Collections.Generic;
using Cairo;
using NUnit.Framework;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class GradientRendererTest
{
	private static readonly PointD start = new (100, 50);
	private static readonly PointD end = new (140, 80); // The length is 50.

	private static readonly ColorBgra transparent_red = ColorBgra.FromBgra (0, 0, 100, 100);

	[OneTimeSetUp]
	public void Init ()
	{
		Module.Initialize ();
	}

	/// <param name="along">Distance in the direction of the gradient. The end has the distance 1.</param>
	/// <param name="across">Distance in the direction that is reached by a clockwise quarter turn.</param>
	private static double GetPosition (GradientType type, GradientRepeatMode mode, double along, double across)
	{
		GradientRenderer renderer = new (type, mode, start, end);
		return renderer.GetPosition (new PointD (
			start.X + 40 * along - 30 * across,
			start.Y + 30 * along + 40 * across));
	}

	[TestCase (GradientType.Linear, 0.25, 7, 0.25)]
	[TestCase (GradientType.Linear, -0.25, 0, 0)]
	[TestCase (GradientType.Linear, 1.25, 0, 1)]
	[TestCase (GradientType.LinearReflected, -0.25, 3, 0.25)]
	[TestCase (GradientType.Diamond, 0.25, -0.5, 0.75)]
	[TestCase (GradientType.Radial, 0.3, 0.4, 0.5)]
	[TestCase (GradientType.Radial, 3, 4, 1)]
	[TestCase (GradientType.Conical, 0, 5, 0.5)]
	[TestCase (GradientType.Conical, 0, -5, 0.5)]
	[TestCase (GradientType.Conical, -5, 0, 1)]
	[TestCase (GradientType.SpiralClockwise, 0, 0.2, 0.95)]
	[TestCase (GradientType.SpiralClockwise, 0, -0.2, 0.45)]
	[TestCase (GradientType.SpiralCounterclockwise, 0, 0.2, 0.45)]
	[TestCase (GradientType.SpiralCounterclockwise, 0, -0.2, 0.95)]
	[TestCase (GradientType.SpiralCounterclockwise, 0, -0.3, 1)]
	public void PositionWithoutRepeat (GradientType type, double along, double across, double expected)
		=> Assert.That (GetPosition (type, GradientRepeatMode.None, along, across), Is.EqualTo (expected).Within (1e-9));

	[TestCase (GradientRepeatMode.Wrapped, 1.25, 0.25)]
	[TestCase (GradientRepeatMode.Wrapped, -0.25, 0.75)]
	[TestCase (GradientRepeatMode.Wrapped, 7.75, 0.75)]
	[TestCase (GradientRepeatMode.Reflected, 0.25, 0.25)]
	[TestCase (GradientRepeatMode.Reflected, 1.25, 0.75)]
	[TestCase (GradientRepeatMode.Reflected, -0.25, 0.25)]
	[TestCase (GradientRepeatMode.Reflected, 2.25, 0.25)]
	public void PositionWithRepeat (GradientRepeatMode mode, double along, double expected)
		=> Assert.That (GetPosition (GradientType.Linear, mode, along, 0.3), Is.EqualTo (expected).Within (1e-9));

	/// <summary>
	/// The turns of a repeated spiral fit together where the angle starts again.
	/// </summary>
	[Test]
	public void RepeatedSpiralHasNoSeam (
		[Values (GradientType.SpiralClockwise, GradientType.SpiralCounterclockwise)] GradientType type,
		[Values (GradientRepeatMode.Wrapped, GradientRepeatMode.Reflected)] GradientRepeatMode mode,
		[Values (0.3, 0.7, 1.4, 2.6, 3.2)] double distance)
	{
		double above = GetPosition (type, mode, distance, -1e-6);
		double below = GetPosition (type, mode, distance, 1e-6);
		Assert.That (above, Is.EqualTo (below).Within (1e-4));
	}

	[Test]
	public void EndColorIsUsedWithoutLength ([Values] GradientType type, [Values] GradientRepeatMode mode)
	{
		GradientRenderer renderer = new (type, mode, start, start);
		Assert.That (renderer.GetPosition (start), Is.EqualTo (1));
		Assert.That (renderer.GetPosition (end), Is.EqualTo (1));
	}

	private static List<ColorBgra> Render (GradientType type, GradientRepeatMode mode, PointI location, PointD end, ColorBgra startColor, ColorBgra endColor)
	{
		using ImageSurface surface = CairoExtensions.CreateImageSurface (Format.Argb32, 40, 30);
		GradientRenderer renderer = new (type, mode, new PointD (10, 10), end);
		renderer.Render (surface, location, startColor, endColor);
		return [.. surface.GetReadOnlyPixelData ()];
	}

	[Test]
	public void ColorsAreInterpolated ()
	{
		List<ColorBgra> pixels = Render (GradientType.Linear, GradientRepeatMode.None, PointI.Zero, new PointD (30, 10), ColorBgra.Black, transparent_red);

		Assert.That (pixels[9], Is.EqualTo (ColorBgra.Black));
		Assert.That (pixels[30], Is.EqualTo (transparent_red));

		// The center of this pixel is at 19.5 / 20 of the gradient.
		Assert.That (pixels[29].A, Is.EqualTo (255 + (100 - 255) * 0.975).Within (0.51));
		Assert.That (pixels[29].R, Is.EqualTo (97.5).Within (0.51));
	}

	[Test]
	public void LocationMovesTheGradient ([Values] GradientType type, [Values] GradientRepeatMode mode)
	{
		List<ColorBgra> complete = Render (type, mode, PointI.Zero, new PointD (17, 13), ColorBgra.Black, ColorBgra.White);
		List<ColorBgra> moved = Render (type, mode, new PointI (5, 3), new PointD (17, 13), ColorBgra.Black, ColorBgra.White);

		for (int y = 0; y < 27; y++)
			for (int x = 0; x < 35; x++)
				Assert.That (moved[y * 40 + x], Is.EqualTo (complete[(y + 3) * 40 + x + 5]));
	}

	/// <summary>
	/// A pixel that contains an edge gets a color between both sides.
	/// </summary>
	[Test]
	public void EdgesAreAntialiased ()
	{
		// The gradient starts again at x = 20.5.
		List<ColorBgra> pixels = Render (GradientType.Linear, GradientRepeatMode.Wrapped, PointI.Zero, new PointD (20.5, 10), ColorBgra.Black, ColorBgra.White);

		Assert.That (pixels[19].R, Is.GreaterThan (220));
		Assert.That (pixels[20].R, Is.EqualTo (128).Within (12));
		Assert.That (pixels[21].R, Is.LessThan (35));
	}

	[Test]
	public void ColorsStayPremultiplied ([Values] GradientType type, [Values] GradientRepeatMode mode)
	{
		foreach (ColorBgra pixel in Render (type, mode, PointI.Zero, new PointD (13, 11), transparent_red, ColorBgra.Transparent)) {
			Assert.That (pixel.R, Is.LessThanOrEqualTo (pixel.A));
			Assert.That (pixel.A, Is.LessThanOrEqualTo (100));
		}
	}

	[Test]
	public void TransparencyIsMultipliedOrReplaced ([Values] bool replaceAlpha)
	{
		using ImageSurface surface = CairoExtensions.CreateImageSurface (Format.Argb32, 40, 1);
		surface.GetPixelData ().Fill (transparent_red);

		GradientRenderer renderer = new (GradientType.Linear, GradientRepeatMode.None, new PointD (10, 0), new PointD (30, 0));
		renderer.RenderTransparency (surface, PointI.Zero, 255, 0, replaceAlpha);

		ReadOnlySpan<ColorBgra> pixels = surface.GetReadOnlyPixelData ();

		Assert.That (pixels[5], Is.EqualTo (replaceAlpha ? ColorBgra.FromBgra (0, 0, 255, 255) : transparent_red));
		Assert.That (pixels[20].A, Is.EqualTo ((replaceAlpha ? 255 : 100) * 0.475).Within (1));
		Assert.That (pixels[35], Is.EqualTo (ColorBgra.Transparent));
	}
}
