using System;
using System.Collections.Generic;
using System.Linq;
using Cairo;
using NUnit.Framework;
using Pinta.Core;

namespace Pinta.Effects.Tests;

/// <summary>
/// Tests the results of the effects and adjustments that were added in Peters Paint with small
/// images for which the correct result is known.
/// </summary>
[TestFixture]
[Parallelizable (ParallelScope.Children)]
internal sealed class NewEffectsTest
{
	private static readonly ColorBgra gray = ColorBgra.FromBgr (128, 128, 128);
	private static readonly ColorBgra half_red = ColorBgra.FromBgra (0, 0, 128, 128);

	private static readonly IServiceProvider services = Utilities.CreateMockServices ();

	private static ImageSurface CreateImage (int width, int height, Func<int, int, ColorBgra> getColor)
	{
		ImageSurface surface = CairoExtensions.CreateImageSurface (Format.Argb32, width, height);
		Span<ColorBgra> data = surface.GetPixelData ();
		for (int y = 0; y < height; y++)
			for (int x = 0; x < width; x++)
				data[y * width + x] = getColor (x, y);
		surface.MarkDirty ();
		return surface;
	}

	/// <summary>
	/// Renders tileable effects in rows, like the application does.
	/// </summary>
	private static ImageSurface Render (BaseEffect effect, ImageSurface source, RectangleI? area = null)
	{
		ImageSurface result = CairoExtensions.CreateImageSurface (Format.Argb32, source.Width, source.Height);
		RectangleI bounds = area ?? source.GetBounds ();
		IEnumerable<RectangleI> tiles = effect.IsTileable ? bounds.ToRows () : [bounds];
		foreach (RectangleI tile in tiles)
			effect.Render (source, result, [tile]);
		return result;
	}

	private static ColorBgra RenderColor (BaseEffect effect, ColorBgra color)
	{
		using ImageSurface source = CreateImage (20, 20, (_, _) => color);
		using ImageSurface result = Render (effect, source);
		return result.GetColorBgra (new PointI (10, 10));
	}

	private static IEnumerable<BaseEffect> CreateAllEffects ()
	{
		yield return new ExposureEffect (services);
		yield return new TemperatureTintEffect (services);
		yield return new HighlightsShadowsEffect (services);
		yield return new SquareBlurEffect (services);
		yield return new SurfaceBlurEffect (services);
		yield return new SketchBlurEffect (services);
	}

	// All of these leave an area with a single color unchanged unless other settings are chosen.
	[TestCaseSource (nameof (CreateAllEffects))]
	public void UniformColorIsUnchanged (BaseEffect effect)
	{
		foreach (ColorBgra color in new[] { gray, half_red, ColorBgra.Zero, ColorBgra.Black, ColorBgra.White })
			Assert.That (ColorBgra.ColorsWithinTolerance (RenderColor (effect, color), color, 1), $"{effect.Name}: {color} was changed to {RenderColor (effect, color)}");
	}

	[Test]
	public void OnlyTheGivenAreaIsChanged ()
	{
		using ImageSurface source = CreateImage (40, 30, (x, y) => ColorBgra.FromBgr ((byte) (x * 6), (byte) (y * 8), 90));
		RectangleI area = new (10, 5, 12, 9);
		IEnumerable<BaseEffect> effects = CreateAllEffects ().Append (new DropShadowEffect (services)).Append (new InvertAlphaEffect (services));

		foreach (BaseEffect effect in effects) {
			using ImageSurface full = Render (effect, source);
			using ImageSurface part = Render (effect, source, area);

			for (int y = 0; y < source.Height; y++)
				for (int x = 0; x < source.Width; x++) {
					bool inside = area.Contains (x, y);
					ColorBgra expected = inside ? full.GetColorBgra (new PointI (x, y)) : ColorBgra.Zero;
					Assert.That (ColorBgra.ColorsWithinTolerance (part.GetColorBgra (new PointI (x, y)), expected, 1), $"{effect.Name} at {x}, {y}");
				}
		}
	}

	[Test]
	public void ExposureChangesLight ()
	{
		ExposureEffect effect = new (services);
		effect.Data.Exposure = 1;

		// An sRGB value of 128 is 21.6% of the light, and twice as much is 43.2% or 176.
		Assert.That (RenderColor (effect, gray), Is.EqualTo (ColorBgra.FromBgr (176, 176, 176)));

		effect.Data.Exposure = -1;
		Assert.That (RenderColor (effect, ColorBgra.White), Is.EqualTo (ColorBgra.FromBgr (188, 188, 188)));
	}

	[Test]
	public void TemperatureAndTint ()
	{
		TemperatureTintEffect effect = new (services);

		effect.Data.Temperature = 50;
		ColorBgra warm = RenderColor (effect, gray);
		Assert.That (warm.R, Is.GreaterThan (warm.G));
		Assert.That (warm.G, Is.GreaterThan (warm.B));

		effect.Data.Temperature = 0;
		effect.Data.Tint = -50;
		ColorBgra green = RenderColor (effect, gray);
		Assert.That (green.G, Is.GreaterThan (green.R));
		Assert.That (green.R, Is.EqualTo (green.B));
	}

	[Test]
	public void InvertAlpha ()
	{
		InvertAlphaEffect effect = new (services);

		Assert.That (RenderColor (effect, ColorBgra.Zero), Is.EqualTo (ColorBgra.Black));
		Assert.That (RenderColor (effect, ColorBgra.White), Is.EqualTo (ColorBgra.Zero));
		Assert.That (RenderColor (effect, ColorBgra.FromBgra (0, 0, 64, 64)), Is.EqualTo (ColorBgra.FromBgra (0, 0, 191, 191)));
	}

	[Test]
	public void HighlightsAndShadows ()
	{
		HighlightsShadowsEffect effect = new (services);
		ColorBgra dark = ColorBgra.FromBgr (40, 40, 40);
		ColorBgra bright = ColorBgra.FromBgr (220, 220, 220);

		effect.Data.Shadows = 100;
		Assert.That (RenderColor (effect, dark).R, Is.GreaterThan (dark.R + 30));
		Assert.That (RenderColor (effect, bright), Is.EqualTo (bright));

		effect.Data.Shadows = 0;
		effect.Data.Highlights = -100;
		Assert.That (RenderColor (effect, dark), Is.EqualTo (dark));
		Assert.That (RenderColor (effect, bright).R, Is.LessThan (bright.R - 30));

		Assert.That (RenderColor (effect, ColorBgra.White), Is.EqualTo (ColorBgra.White));
		Assert.That (RenderColor (effect, ColorBgra.Black), Is.EqualTo (ColorBgra.Black));
	}

	[Test]
	public void SquareBlurAveragesSquare ()
	{
		SquareBlurEffect effect = new (services);
		effect.Data.Radius = 1;

		using ImageSurface source = CreateImage (7, 7, (x, y) => x == 3 && y == 3 ? ColorBgra.White : ColorBgra.Black);
		using ImageSurface result = Render (effect, source);

		// The light is distributed to 9 pixels.
		for (int y = 0; y < 7; y++)
			for (int x = 0; x < 7; x++) {
				bool inside = Math.Abs (x - 3) <= 1 && Math.Abs (y - 3) <= 1;
				byte expected = (byte) (inside ? 28 : 0);
				Assert.That (result.GetColorBgra (new PointI (x, y)), Is.EqualTo (ColorBgra.FromBgr (expected, expected, expected)));
			}

		effect.Data.GammaBoost = 1;
		using ImageSurface boosted = Render (effect, source);
		Assert.That (boosted.GetColorBgra (new PointI (3, 3)).R, Is.EqualTo (85));
	}

	[Test]
	public void SquareBlurIgnoresColorOfTransparentPixels ()
	{
		SquareBlurEffect effect = new (services);
		effect.Data.Radius = 2;

		using ImageSurface source = CreateImage (20, 20, (x, _) => x < 10 ? ColorBgra.White : ColorBgra.Zero);
		using ImageSurface result = Render (effect, source);
		ColorBgra edge = result.GetColorBgra (new PointI (10, 10));

		Assert.That (edge.A, Is.InRange (90, 115));
		Assert.That (edge.ToStraightAlpha (), Is.EqualTo (ColorBgra.FromBgra (255, 255, 255, edge.A)));
	}

	[Test]
	public void SurfaceBlurKeepsEdges ()
	{
		SurfaceBlurEffect effect = new (services);
		effect.Data.Radius = 4;
		effect.Data.Threshold = 10;

		// Two areas with a small amount of noise
		using ImageSurface source = CreateImage (40, 20, (x, y) => {
			byte value = (byte) ((x < 20 ? 50 : 200) + (x + y) % 2 * 6);
			return ColorBgra.FromBgr (value, value, value);
		});
		using ImageSurface result = Render (effect, source);

		Assert.That (result.GetColorBgra (new PointI (19, 10)).R, Is.InRange (52, 54));
		Assert.That (result.GetColorBgra (new PointI (20, 10)).R, Is.InRange (202, 204));
	}

	[Test]
	public void SketchBlurRemovesNoise ()
	{
		SketchBlurEffect effect = new (services);
		effect.Data.Radius = 3;
		effect.Data.Smoothness = 1;

		using ImageSurface source = CreateImage (21, 21, (x, y) => x == 10 && y == 10 ? ColorBgra.White : (x == 5 && y == 5 ? ColorBgra.Black : gray));

		using ImageSurface median = Render (effect, source);
		Assert.That (median.GetColorBgra (new PointI (10, 10)), Is.EqualTo (gray));
		Assert.That (median.GetColorBgra (new PointI (5, 5)), Is.EqualTo (gray));

		effect.Data.Percentile = 100;
		using ImageSurface bright = Render (effect, source);
		Assert.That (bright.GetColorBgra (new PointI (11, 11)), Is.EqualTo (ColorBgra.White));

		effect.Data.Percentile = 0;
		using ImageSurface dark = Render (effect, source);
		Assert.That (dark.GetColorBgra (new PointI (5, 7)), Is.EqualTo (ColorBgra.Black));
	}

	[Test]
	public void DropShadow ()
	{
		DropShadowEffect effect = new (services);
		effect.Data.Radius = 0;
		effect.Data.Distance = 5;
		effect.Data.Angle = new DegreesAngle (0);
		effect.Data.Opacity = 50;

		using ImageSurface source = CreateImage (30, 30, (x, y) => x is >= 10 and < 15 && y is >= 10 and < 15 ? ColorBgra.White : ColorBgra.Zero);
		ColorBgra expectedShadow = ColorBgra.FromBgra (0, 0, 0, 128);

		using ImageSurface result = Render (effect, source);
		Assert.That (result.GetColorBgra (new PointI (12, 12)), Is.EqualTo (ColorBgra.White));
		Assert.That (result.GetColorBgra (new PointI (17, 12)), Is.EqualTo (expectedShadow));
		Assert.That (result.GetColorBgra (new PointI (21, 12)), Is.EqualTo (ColorBgra.Zero));
		Assert.That (result.GetColorBgra (new PointI (12, 17)), Is.EqualTo (ColorBgra.Zero));

		// Down
		effect.Data.Angle = new DegreesAngle (270);
		effect.Data.ShadowOnly = true;
		using ImageSurface shadowOnly = Render (effect, source);
		Assert.That (shadowOnly.GetColorBgra (new PointI (12, 12)), Is.EqualTo (ColorBgra.Zero));
		Assert.That (shadowOnly.GetColorBgra (new PointI (12, 17)), Is.EqualTo (expectedShadow));
	}

	[Test]
	public void DropShadowFadesOut ()
	{
		DropShadowEffect effect = new (services);
		effect.Data.Radius = 6;
		effect.Data.Distance = 0;
		effect.Data.Opacity = 100;

		using ImageSurface source = CreateImage (60, 60, (x, y) => x is >= 20 and < 40 && y is >= 20 and < 40 ? ColorBgra.White : ColorBgra.Zero);
		using ImageSurface result = Render (effect, source);

		byte[] alpha = [.. Enumerable.Range (40, 8).Select (x => result.GetColorBgra (new PointI (x, 30)).A)];
		Assert.That (alpha, Is.Ordered.Descending);
		Assert.That (alpha[0], Is.InRange (90, 127));
		Assert.That (alpha[6], Is.Zero);
	}
}
