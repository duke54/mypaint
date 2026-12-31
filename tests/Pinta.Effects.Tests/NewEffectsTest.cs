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
		yield return new ColorBalanceEffect (services);
		yield return new ExposureEffect (services);
		yield return new TemperatureTintEffect (services);
		yield return new HighlightsShadowsEffect (services);
		yield return new SquareBlurEffect (services);
		yield return new SurfaceBlurEffect (services);
		yield return new SketchBlurEffect (services);
		yield return new CrystalizeEffect (services);
		yield return new MorphologyEffect (services);
		yield return new SpherizeEffect (services);
		yield return new WavesEffect (services);
	}

	private static T Create<T> (Action<T> setUp) where T : BaseEffect
	{
		T effect = (T) Activator.CreateInstance (typeof (T), services)!;
		setUp (effect);
		return effect;
	}

	private static double GetMeanRed (ImageSurface image)
	{
		double sum = 0;
		foreach (ColorBgra color in image.GetReadOnlyPixelData ())
			sum += color.R;
		return sum / (image.Width * image.Height);
	}

	private static void AssertSamePixels (ImageSurface actual, ImageSurface expected, string message)
		=> Assert.That (actual.GetReadOnlyPixelData ().SequenceEqual (expected.GetReadOnlyPixelData ()), message);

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
		// The cells of the Crystalize effect start in the corner of the area.
		using ImageSurface source = CreateImage (40, 30, (x, y) => ColorBgra.FromBgr ((byte) (x * 6), (byte) (y * 8), 90));
		RectangleI area = new (10, 5, 12, 9);
		IEnumerable<BaseEffect> effects = CreateAllEffects ().Where (effect => effect is not CrystalizeEffect).Concat ([
			new BevelObjectEffect (services),
			new DropShadowEffect (services),
			new GridEffect (services),
			new HalftoneEffect (services),
			new InnerShadowEffect (services),
			new InvertAlphaEffect (services),
			new LinocutEffect (services),
			new OrderedDitherEffect (services),
			new TurbulenceEffect (services),
		]);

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

	/// <summary>
	/// An opaque square with 20 pixels in the middle of a transparent image with 60 pixels
	/// </summary>
	private static ImageSurface CreateSquare (ColorBgra color)
		=> CreateImage (60, 60, (x, y) => x is >= 20 and < 40 && y is >= 20 and < 40 ? color : ColorBgra.Zero);

	[Test]
	public void InnerShadow ()
	{
		InnerShadowEffect effect = new (services);
		effect.Data.Radius = 0;
		effect.Data.Distance = 5;
		effect.Data.Angle = new DegreesAngle (0);
		effect.Data.Opacity = 50;

		using ImageSurface source = CreateSquare (ColorBgra.White);

		// The shadow of the left edge
		using ImageSurface result = Render (effect, source);
		Assert.That (ColorBgra.ColorsWithinTolerance (result.GetColorBgra (new PointI (22, 30)), gray, 1));
		Assert.That (result.GetColorBgra (new PointI (27, 30)), Is.EqualTo (ColorBgra.White));
		Assert.That (result.GetColorBgra (new PointI (38, 30)), Is.EqualTo (ColorBgra.White));
		Assert.That (result.GetColorBgra (new PointI (10, 30)), Is.EqualTo (ColorBgra.Zero));

		effect.Data.ShadowOnly = true;
		using ImageSurface shadowOnly = Render (effect, source);
		Assert.That (shadowOnly.GetColorBgra (new PointI (22, 30)), Is.EqualTo (ColorBgra.FromBgra (0, 0, 0, 128)));
		Assert.That (shadowOnly.GetColorBgra (new PointI (27, 30)), Is.EqualTo (ColorBgra.Zero));
	}

	[Test]
	public void BevelObjectLightsTheEdges ()
	{
		BevelObjectEffect effect = new (services);
		effect.Data.Width = 6;
		effect.Data.Strength = 50;

		using ImageSurface source = CreateSquare (gray);

		// The light comes from the left.
		effect.Data.Angle = new DegreesAngle (180);
		using ImageSurface result = Render (effect, source);
		Assert.That (result.GetColorBgra (new PointI (20, 30)).R, Is.InRange (180, 192));
		Assert.That (result.GetColorBgra (new PointI (39, 30)).R, Is.InRange (64, 75));
		Assert.That (result.GetColorBgra (new PointI (30, 30)), Is.EqualTo (gray));
		Assert.That (result.GetColorBgra (new PointI (30, 20)), Is.EqualTo (gray));
		Assert.That (result.GetColorBgra (new PointI (19, 30)), Is.EqualTo (ColorBgra.Zero));

		// The light comes from the top.
		effect.Data.Angle = new DegreesAngle (90);
		using ImageSurface top = Render (effect, source);
		Assert.That (top.GetColorBgra (new PointI (30, 20)).R, Is.InRange (180, 192));
		Assert.That (top.GetColorBgra (new PointI (30, 39)).R, Is.InRange (64, 75));
	}

	[Test]
	public void EdgeOfTheCanvasIsOptional ()
	{
		BevelObjectEffect bevel = new (services);
		InnerShadowEffect shadow = new (services);

		Assert.That (RenderCorner (bevel), Is.EqualTo (gray));
		Assert.That (RenderCorner (shadow), Is.EqualTo (gray));

		bevel.Data.CanvasEdge = true;
		shadow.Data.CanvasEdge = true;

		Assert.That (RenderCorner (bevel).R, Is.GreaterThan (150));
		Assert.That (RenderCorner (shadow).R, Is.LessThan (100));

		static ColorBgra RenderCorner (BaseEffect effect)
		{
			using ImageSurface source = CreateImage (50, 50, (_, _) => gray);
			using ImageSurface result = Render (effect, source);
			return result.GetColorBgra (new PointI (0, 0));
		}
	}

	[TestCase (GridEffect.GridPattern.Grid, "XXXXXXXX,X...X...,X...X...,XXXXXXXX,X...X...,X...X...")]
	[TestCase (GridEffect.GridPattern.Checkerboard, "XXXX....,XXXX....,XXXX....,....XXXX,....XXXX,....XXXX")]
	[TestCase (GridEffect.GridPattern.HorizontalLines, "XXXXXXXX,........,........,XXXXXXXX,........,........")]
	[TestCase (GridEffect.GridPattern.VerticalLines, "X...X...,X...X...,X...X...,X...X...,X...X...,X...X...")]
	public void GridPatterns (GridEffect.GridPattern pattern, string expected)
	{
		GridEffect effect = new (services);
		effect.Data.Pattern = pattern;
		effect.Data.CellWidth = 4;
		effect.Data.CellHeight = 3;
		effect.Data.Linked = false;

		using ImageSurface source = CreateImage (8, 6, (_, _) => half_red);
		using ImageSurface onImage = Render (effect, source);
		Assert.That (GetText (onImage, half_red), Is.EqualTo (expected));

		effect.Data.KeepImage = false;
		using ImageSurface onBackground = Render (effect, source);
		Assert.That (GetText (onBackground, ColorBgra.White), Is.EqualTo (expected));

		static string GetText (ImageSurface image, ColorBgra background)
			=> string.Join (',', Enumerable.Range (0, image.Height).Select (y => string.Concat (Enumerable.Range (0, image.Width).Select (x => {
				ColorBgra color = image.GetColorBgra (new PointI (x, y));
				return color == ColorBgra.Black ? 'X' : color == background ? '.' : '?';
			}))));
	}

	[Test]
	public void GridCanBeTransparent ()
	{
		GridEffect effect = Create<GridEffect> (effect => effect.Data.Color = new Color (0, 0, 1, 0.5));
		using ImageSurface source = CreateImage (8, 6, (_, _) => ColorBgra.White);
		using ImageSurface result = Render (effect, source);
		Assert.That (ColorBgra.ColorsWithinTolerance (result.GetColorBgra (new PointI (0, 0)), ColorBgra.FromBgr (255, 128, 128), 1));
	}

	[Test]
	public void ColorBalanceChangesTones ()
	{
		ColorBgra dark = ColorBgra.FromBgr (30, 30, 30);
		ColorBgra bright = ColorBgra.FromBgr (225, 225, 225);

		ColorBalanceEffect shadows = Create<ColorBalanceEffect> (effect => effect.Data.ShadowsRed = 100);
		Assert.That (GetRedShift (shadows, dark), Is.GreaterThan (30));
		Assert.That (GetRedShift (shadows, bright), Is.LessThan (5));

		ColorBalanceEffect highlights = Create<ColorBalanceEffect> (effect => effect.Data.HighlightsRed = 100);
		Assert.That (GetRedShift (highlights, dark), Is.LessThan (5));
		Assert.That (GetRedShift (highlights, bright), Is.GreaterThan (20));

		ColorBalanceEffect midtones = Create<ColorBalanceEffect> (effect => effect.Data.MidtonesRed = -100);
		Assert.That (GetRedShift (midtones, gray), Is.LessThan (-60));

		static int GetRedShift (BaseEffect effect, ColorBgra color)
		{
			ColorBgra result = RenderColor (effect, color);
			return result.R - result.G;
		}
	}

	[Test]
	public void ColorBalanceKeepsBrightness ([Values (-100, 40, 100)] int value)
	{
		ColorBalanceEffect effect = new (services);
		effect.Data.ShadowsRed = value;
		effect.Data.MidtonesGreen = value;
		effect.Data.HighlightsBlue = value;

		foreach (ColorBgra color in new[] { ColorBgra.Black, ColorBgra.White, gray, ColorBgra.FromBgr (200, 60, 20), ColorBgra.FromBgr (10, 240, 250) })
			Assert.That (GetBrightness (RenderColor (effect, color)), Is.EqualTo (GetBrightness (color)).Within (1.5));

		static double GetBrightness (ColorBgra color)
			=> 0.299 * color.R + 0.587 * color.G + 0.114 * color.B;
	}

	/// <summary>
	/// A gap between the tiles or a missing tile would show the color of the grout.
	/// </summary>
	[Test]
	public void MosaicTilesCoverTheImage ([Values] MosaicTileShape shape, [Values (5, 24)] int size)
	{
		// The corners of cobblestones are round.
		if (shape == MosaicTileShape.Cobblestone)
			Assert.Pass ();

		MosaicEffect effect = Create<MosaicEffect> (effect => {
			effect.Data.TileShape = shape;
			effect.Data.TileSize = size;
			effect.Data.GroutWidth = 0;
			effect.Data.BevelDepth = 0;
			effect.Data.GroutColor = new Color (0, 1, 0);
		});

		foreach (ColorBgra color in new[] { gray, half_red }) {
			using ImageSurface source = CreateImage (97, 64, (_, _) => color);
			using ImageSurface result = Render (effect, source);
			for (int y = 0; y < source.Height; y++)
				for (int x = 0; x < source.Width; x++)
					Assert.That (ColorBgra.ColorsWithinTolerance (result.GetColorBgra (new PointI (x, y)), color, 2), $"{x}, {y}: {result.GetColorBgra (new PointI (x, y))}");
		}
	}

	[Test]
	public void MosaicSquareTilesShowTheAverageColor ()
	{
		MosaicEffect effect = Create<MosaicEffect> (effect => {
			effect.Data.TileSize = 10;
			effect.Data.GroutWidth = 0;
			effect.Data.BevelDepth = 0;
		});

		using ImageSurface source = CreateImage (40, 40, (x, y) => (x + y) % 2 == 0 ? ColorBgra.Black : ColorBgra.White);
		using ImageSurface result = Render (effect, source);

		foreach (ColorBgra color in result.GetReadOnlyPixelData ())
			Assert.That (ColorBgra.ColorsWithinTolerance (color, gray, 2), color.ToString ());
	}

	[Test]
	public void MorphologyChangesTheSizeOfShapes ()
	{
		using ImageSurface source = CreateImage (20, 20, (x, y) => x == 9 && y == 8 ? ColorBgra.White : ColorBgra.Black);

		MorphologyEffect effect = Create<MorphologyEffect> (effect => {
			effect.Data.Mode = MorphologyEffect.MorphologyMode.Dilate;
			effect.Data.Linked = false;
			effect.Data.Width = 5;
			effect.Data.Height = 3;
		});

		using ImageSurface dilated = Render (effect, source);
		using ImageSurface expected = CreateImage (20, 20, (x, y) => x is >= 7 and <= 11 && y is >= 7 and <= 9 ? ColorBgra.White : ColorBgra.Black);
		AssertSamePixels (dilated, expected, "Dilate");

		effect.Data.Mode = MorphologyEffect.MorphologyMode.Erode;
		using ImageSurface eroded = Render (effect, dilated);
		AssertSamePixels (eroded, source, "Erode");
	}

	[Test]
	public void SpherizeOnlyChangesTheSphere ()
	{
		// The mock services use an image with this size.
		using ImageSurface source = CreateImage (250, 250, (x, y) => ColorBgra.FromBgr ((byte) x, (byte) y, 0));
		SpherizeEffect effect = Create<SpherizeEffect> (effect => effect.Data.Radius = 50);
		using ImageSurface result = Render (effect, source);

		Assert.That (result.GetColorBgra (new PointI (125, 60)), Is.EqualTo (source.GetColorBgra (new PointI (125, 60))));

		// The center is enlarged, so that a position on the right shows a pixel that is closer to the center.
		Assert.That (result.GetColorBgra (new PointI (155, 125)).B, Is.InRange (135, 153));

		effect.Data.Amount = -100;
		using ImageSurface inverse = Render (effect, source);
		Assert.That (inverse.GetColorBgra (new PointI (155, 125)).B, Is.GreaterThan (157));
	}

	[Test]
	public void SquareWavesMoveColumns ()
	{
		using ImageSurface source = CreateImage (250, 250, (_, y) => ColorBgra.FromBgr ((byte) y, (byte) y, (byte) y));
		WavesEffect effect = Create<WavesEffect> (effect => {
			effect.Data.Waveform = WavesEffect.WavesWaveform.Square;
			effect.Data.Wavelength = 40;
			effect.Data.Amplitude = 7;
		});
		using ImageSurface result = Render (effect, source);

		int first = result.GetColorBgra (new PointI (125 + 10, 100)).R;
		int second = result.GetColorBgra (new PointI (125 + 30, 100)).R;
		Assert.That (new[] { first, second }, Is.EquivalentTo (new[] { 93, 107 }));
	}

	[Test]
	public void WavesWithoutAmplitudeChangeNothing ([Values] WavesEffect.WavesPattern pattern)
	{
		using ImageSurface source = CreateImage (250, 250, (x, y) => ColorBgra.FromBgr ((byte) x, (byte) y, 0));
		WavesEffect effect = Create<WavesEffect> (effect => {
			effect.Data.Pattern = pattern;
			effect.Data.Amplitude = 0;
			effect.Data.Quality = 1;
		});
		using ImageSurface result = Render (effect, source);
		AssertSamePixels (result, source, pattern.ToString ());
	}

	[Test]
	public void OrderedDitherKeepsTheAverage ([Values] DitherMatrixType matrix, [Values (2, 3, 5)] int levels)
	{
		OrderedDitherEffect effect = Create<OrderedDitherEffect> (effect => {
			effect.Data.Matrix = matrix;
			effect.Data.Levels = levels;
		});

		foreach (int value in new[] { 0, 64, 128, 200, 255 }) {
			using ImageSurface source = CreateImage (64, 64, (_, _) => ColorBgra.FromBgr (0, 0, (byte) value));
			using ImageSurface result = Render (effect, source);

			// A matrix with 2x2 pixels has only four different thresholds.
			double tolerance = matrix == DitherMatrixType.Bayer2x2 ? 33 : 9;
			Assert.That (GetMeanRed (result), Is.EqualTo (value).Within (value is 0 or 255 ? 0 : tolerance));

			foreach (ColorBgra color in result.GetReadOnlyPixelData ())
				Assert.That (Enumerable.Range (0, levels).Any (level => Math.Abs (color.R - level * 255d / (levels - 1)) <= 0.5));
		}
	}

	[Test]
	public void HalftoneKeepsTheAverage ([Values] HalftoneEffect.HalftonePattern pattern, [Values] bool isMonochrome)
	{
		HalftoneEffect effect = Create<HalftoneEffect> (effect => {
			effect.Data.Pattern = pattern;
			effect.Data.Monochrome = isMonochrome;
			effect.Data.Softness = 0;
			effect.Data.Quality = 4;
			effect.Data.BlackGeneration = 100;
		});

		foreach (int value in new[] { 0, 50, 128, 200, 255 }) {
			using ImageSurface source = CreateImage (160, 160, (_, _) => ColorBgra.FromBgr ((byte) value, (byte) value, (byte) value));
			using ImageSurface result = Render (effect, source);
			Assert.That (GetMeanRed (result), Is.EqualTo (value).Within (4));
		}
	}

	[Test]
	public void TurbulenceDependsOnTheSeed ()
	{
		using ImageSurface source = CreateImage (60, 60, (_, _) => ColorBgra.Zero);
		TurbulenceEffect effect = new (services);
		using ImageSurface first = Render (effect, source);
		using ImageSurface second = Render (effect, source);
		effect.Data.Seed = new (1);
		using ImageSurface third = Render (effect, source);

		AssertSamePixels (second, first, "The same settings must have the same result.");
		Assert.That (third.GetReadOnlyPixelData ().SequenceEqual (first.GetReadOnlyPixelData ()), Is.False);
		foreach (ColorBgra color in first.GetReadOnlyPixelData ())
			Assert.That (color.A, Is.EqualTo (255));

		// White does not change with this mode, and the pattern does not change on white.
		effect.Data.Seed = new (0);
		effect.Data.BlendMode = UserBlendOps.GetBlendModeName (BlendMode.Multiply);
		using ImageSurface white = CreateImage (60, 60, (_, _) => ColorBgra.White);
		using ImageSurface multiplied = Render (effect, white);
		AssertSamePixels (multiplied, first, "Multiply");
	}

	[Test]
	public void StraightenRotatesTheImage ([Values] StraightenEffect.StraightenSampling sampling)
	{
		// A line that falls by 10 degrees
		double slope = Math.Tan (10 * Math.PI / 180);
		using ImageSurface source = CreateImage (250, 250, (x, y) => y - 125 > (x - 125) * slope ? ColorBgra.White : ColorBgra.Black);
		StraightenEffect effect = Create<StraightenEffect> (effect => {
			effect.Data.Angle = 10;
			effect.Data.Sampling = sampling;
		});
		using ImageSurface result = Render (effect, source);

		foreach (ColorBgra color in result.GetReadOnlyPixelData ())
			Assert.That (color.A, Is.EqualTo (255));

		foreach (int x in new[] { 0, 60, 125, 190, 249 }) {
			Assert.That (result.GetColorBgra (new PointI (x, 121)), Is.EqualTo (ColorBgra.Black), $"{x}");
			Assert.That (result.GetColorBgra (new PointI (x, 129)), Is.EqualTo (ColorBgra.White), $"{x}");
		}
	}

	[Test]
	public void LinocutLinesAreWiderInDarkAreas ([Values] LinocutEffect.LinocutLineMode mode)
	{
		LinocutEffect effect = Create<LinocutEffect> (effect => {
			effect.Data.LineMode = mode;
			effect.Data.Contrast = 0;
		});

		foreach (int value in new[] { 0, 60, 128, 190, 255 }) {
			using ImageSurface source = CreateImage (120, 120, (_, _) => ColorBgra.FromBgr ((byte) value, (byte) value, (byte) value));
			using ImageSurface result = Render (effect, source);
			Assert.That (GetMeanRed (result), Is.EqualTo (value).Within (value is 0 or 255 ? 0 : 20));
		}
	}

	[Test]
	public void PointillismDotsHaveTheColorOfTheImage ()
	{
		PointillismEffect effect = Create<PointillismEffect> (effect => effect.Data.ColorJitter = 0);
		using ImageSurface source = CreateImage (60, 60, (_, _) => gray);
		using ImageSurface result = Render (effect, source);

		int dots = 0;
		foreach (ColorBgra color in result.GetReadOnlyPixelData ()) {
			Assert.That (color.R, Is.InRange (127, 255));
			dots += color == gray ? 1 : 0;
		}
		Assert.That (dots, Is.GreaterThan (60 * 60 / 3));
	}

	[Test]
	public void StainedGlassHasCellsAndLead ()
	{
		StainedGlassEffect effect = Create<StainedGlassEffect> (effect => effect.Data.BevelDepth = 0);
		using ImageSurface source = CreateImage (90, 90, (_, _) => gray);
		using ImageSurface result = Render (effect, source);
		ReadOnlySpan<ColorBgra> pixels = result.GetReadOnlyPixelData ();

		Assert.That (pixels.Count (gray), Is.GreaterThan (90 * 90 / 2));
		Assert.That (pixels.Count (ColorBgra.Black), Is.GreaterThan (90 * 90 / 50));
	}
}
