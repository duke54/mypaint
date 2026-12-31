using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Cairo;
using NUnit.Framework;
using Pinta.Core;

namespace Pinta.Effects.Tests;

/// <summary>
/// Tests the effects and adjustments that offer the functions of popular paint.net plugins.
/// </summary>
[TestFixture]
[Parallelizable (ParallelScope.Children)]
internal sealed class PluginEffectsTest
{
	private const int WIDTH = 48;
	private const int HEIGHT = 36;

	private static readonly IServiceProvider services = CreateServices (new (0, 0, WIDTH, HEIGHT));

	private static readonly ColorBgra red = ColorBgra.FromBgr (0, 0, 255);
	private static readonly ColorBgra green = ColorBgra.FromBgr (0, 255, 0);
	private static readonly ColorBgra blue = ColorBgra.FromBgr (255, 0, 0);

	private static ServiceManager CreateServices (RectangleI bounds)
	{
		ServiceManager manager = new ();
		manager.AddService<IPaletteService> (new MockPalette ());
		manager.AddService<IChromeService> (new MockChromeManager ());
		manager.AddService<IWorkspaceService> (new MockWorkspaceService (bounds.Size));
		manager.AddService<ISystemService> (new MockSystemService ());
		manager.AddService<ILivePreview> (new MockLivePreview (bounds));
		return manager;
	}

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

	private static ImageSurface CreateImage (Func<int, int, ColorBgra> getColor) => CreateImage (WIDTH, HEIGHT, getColor);

	/// <summary>
	/// Creates an image with opaque, translucent and transparent parts.
	/// </summary>
	private static ImageSurface CreateColorfulImage (int width = WIDTH, int height = HEIGHT)
		=> CreateImage (width, height, (x, y) => {
			byte alpha = ((x / 6 + y / 5) % 4) switch { 0 => 0, 1 => (byte) (x * 5 + 8), _ => 255 };
			return ColorBgra.FromBgra ((byte) (x * 5), (byte) (y * 7), (byte) ((x ^ y) * 4), alpha).ToPremultipliedAlpha ();
		});

	private static ImageSurface CreateMask (int width = WIDTH, int height = HEIGHT)
		=> CreateImage (width, height, (x, y) => IsSelected (x, y) ? ColorBgra.White : ColorBgra.Zero);

	private static bool IsSelected (int x, int y) => x is >= 8 and < 30 && y is >= 6 and < 24;

	/// <summary>
	/// All effects that use the new base class.
	/// </summary>
	private static IEnumerable<Type> GetEffectTypes ()
		=> typeof (OptionsEffect<>).Assembly.GetTypes ().Where (type => !type.IsAbstract && IsOptionsEffect (type));

	private static bool IsOptionsEffect (Type? type)
		=> type is not null && ((type.IsGenericType && type.GetGenericTypeDefinition () == typeof (OptionsEffect<>)) || IsOptionsEffect (type.BaseType));

	/// <summary>
	/// Creates an effect. The images that it would collect in the application are replaced by test images.
	/// </summary>
	private static BaseEffect Create (Type type, IServiceProvider? effectServices = null, int width = WIDTH, int height = HEIGHT)
	{
		BaseEffect effect = (BaseEffect) Activator.CreateInstance (type, effectServices ?? services)!;

		type.GetProperty ("Mask", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue (effect, CreateMask (width, height));

		if (effect is ImageFillEffect fill)
			fill.Image = CreateColorfulImage (11, 7);
		if (effect is ApplyAlphaMaskEffect mask)
			mask.SetImages (new (CreateColorfulImage (11, 7), CreateColorfulImage (width, height)));
		if (effect is ColorMatchEffect match)
			match.SetReferences (CreateColorfulImage (11, 7), null, null);

		return effect;
	}

	private static T Create<T> (Action<T> setUp) where T : BaseEffect
	{
		T effect = (T) Create (typeof (T));
		setUp (effect);
		return effect;
	}

	/// <summary>
	/// Renders tileable effects in rows, like the application does.
	/// </summary>
	private static ImageSurface Render (BaseEffect effect, ImageSurface source, RectangleI? area = null)
	{
		ImageSurface result = CairoExtensions.CreateImageSurface (Format.Argb32, source.Width, source.Height);
		RectangleI bounds = area ?? source.GetBounds ();
		BaseEffect renderer = effect.Clone ();
		IEnumerable<RectangleI> tiles = effect.IsTileable ? bounds.ToRows () : [bounds];
		foreach (RectangleI tile in tiles)
			renderer.Render (source, result, [tile]);
		return result;
	}

	private static ColorBgra RenderColor (BaseEffect effect, ColorBgra color)
	{
		using ImageSurface source = CreateImage ((_, _) => color);
		using ImageSurface result = Render (effect, source);
		return Get (result, 20, 15);
	}

	private static ColorBgra Get (ImageSurface image, int x, int y) => image.GetColorBgra (new PointI (x, y));

	private static void AssertClose (ColorBgra actual, ColorBgra expected, int tolerance = 1, string message = "")
		=> Assert.That (ColorBgra.ColorsWithinTolerance (actual, expected, tolerance), $"{message} {actual} instead of {expected}");

	private static void AssertSamePixels (ImageSurface actual, ImageSurface expected, string message = "")
		=> Assert.That (actual.GetReadOnlyPixelData ().SequenceEqual (expected.GetReadOnlyPixelData ()), message);

	/// <summary>
	/// The channels can't be larger than alpha if they were multiplied with it. Cairo rounds each channel on its own.
	/// </summary>
	private static void AssertPremultiplied (ImageSurface image, string message)
	{
		foreach (ColorBgra color in image.GetReadOnlyPixelData ())
			if (Math.Max (color.R, Math.Max (color.G, color.B)) > color.A + 1)
				Assert.Fail ($"{message}: {color}");
	}

	[Test]
	public void AllEffectsAreTested ()
		=> Assert.That (GetEffectTypes ().Count (), Is.GreaterThanOrEqualTo (46));

	[TestCaseSource (nameof (GetEffectTypes))]
	public void OnlyTheGivenAreaIsChanged (Type type)
	{
		RectangleI area = new (10, 5, 23, 17);
		using ImageSurface source = CreateColorfulImage ();
		using ImageSurface result = Render (Create (type, CreateServices (area)), source, area);

		for (int y = 0; y < HEIGHT; y++)
			for (int x = 0; x < WIDTH; x++)
				if (!area.Contains (x, y))
					Assert.That (Get (result, x, y), Is.EqualTo (ColorBgra.Zero), $"{x}, {y}");
	}

	[TestCaseSource (nameof (GetEffectTypes))]
	public void SourceIsUnchanged (Type type)
	{
		using ImageSurface source = CreateColorfulImage ();
		using ImageSurface expected = CreateColorfulImage ();
		using ImageSurface _ = Render (Create (type), source);
		AssertSamePixels (source, expected);
	}

	/// <summary>
	/// Uses every option, and both ends of every range, so that no setting can cause an exception or invalid colors.
	/// </summary>
	[TestCaseSource (nameof (GetEffectTypes))]
	public void AllSettingsAreValid (Type type)
	{
		using ImageSurface source = CreateColorfulImage ();

		foreach (PropertyInfo property in Create (type).EffectData!.GetType ().GetProperties ().Where (property => property.CanWrite))
			foreach (object value in GetValues (property)) {
				BaseEffect effect = Create (type);
				property.SetValue (effect.EffectData, value);
				string message = $"{property.Name} = {value}";
				try {
					using ImageSurface result = Render (effect, source);
					AssertPremultiplied (result, message);
				} catch (Exception e) when (e is not AssertionException) {
					Assert.Fail ($"{message}: {e}");
				}
			}
	}

	private static IEnumerable<object> GetValues (PropertyInfo property)
	{
		Type type = property.PropertyType;
		double? minimum = property.GetCustomAttribute<MinimumValueAttribute> ()?.Value;
		double? maximum = property.GetCustomAttribute<MaximumValueAttribute> ()?.Value;

		if (type.IsEnum)
			return Enum.GetValues (type).Cast<object> ();
		if (type == typeof (bool))
			return [false, true];
		if (type == typeof (int))
			return [(int) (minimum ?? 0), (int) (maximum ?? 100)];
		if (type == typeof (double))
			return [minimum ?? 0, maximum ?? 100];
		if (type == typeof (string))
			return [string.Empty, "Text <&>\nÄ: 5"];
		if (type == typeof (DegreesAngle))
			return [new DegreesAngle (0), new DegreesAngle (90), new DegreesAngle (211)];
		if (type == typeof (CenterOffset<double>))
			return [new CenterOffset<double> (-1, -1), new CenterOffset<double> (1, 1)];
		if (type == typeof (Color))
			return [Color.Transparent, new Color (1, 0, 0, 0.5)];
		if (type == typeof (RandomSeed))
			return [new RandomSeed (int.MaxValue - 1)];
		if (type == typeof (Quadrilateral))
			return [
				new Quadrilateral (new (0.5, 0.5), new (0.5, 0.5), new (0.5, 0.5), new (0.5, 0.5)),
				new Quadrilateral (new (1, 0), new (0, 0), new (1, 1), new (0, 1)),
				new Quadrilateral (new (-3, -2), new (4, 0.1), new (0.9, 5), new (0.2, 0.8)),
			];

		throw new NotSupportedException (type.Name);
	}

	[TestCaseSource (nameof (GetEffectTypes))]
	public void SmallImages (Type type)
	{
		foreach ((int width, int height) in new[] { (1, 1), (1, 9), (9, 1), (2, 3) }) {
			RectangleI bounds = new (0, 0, width, height);
			using ImageSurface source = CreateImage (width, height, (_, _) => red);
			using ImageSurface result = Render (Create (type, CreateServices (bounds), width, height), source);
			AssertPremultiplied (result, $"{width} x {height}");
		}
	}

	// These settings mean that nothing is changed.
	private static IEnumerable<BaseEffect> CreateNeutralEffects ()
	{
		yield return Create<BlackAndWhitePlusEffect> (effect => { (effect.Data.Red, effect.Data.Green, effect.Data.Blue) = (30, 59, 11); });
		yield return Create<CombinedAdjustmentsEffect> (_ => { });
		yield return Create<HueSaturationPlusEffect> (_ => { });
		yield return Create<TransparencyEffect> (effect => effect.Data.Opacity = 100);
		yield return Create<GradientMappingEffect> (effect => effect.Data.Strength = 0);
		yield return Create<ColorMatchEffect> (effect => effect.Data.Strength = 0);
		yield return Create<MetallizeEffect> (effect => effect.Data.Strength = 0);
		yield return Create<PerspectiveEffect> (_ => { });
		yield return Create<GaussianBlurPlusEffect> (effect => effect.Data.HorizontalRadius = 0);
		yield return Create<JitterEffect> (effect => effect.Data.Distance = 0);
		yield return Create<FeatherSelectionEffect> (effect => effect.Data.Strength = 0);
		yield return Create<RemoveDustEffect> (effect => effect.Data.Threshold = 255);
		yield return Create<SeamCarvingEffect> (effect => effect.Data.Width = 100);
		yield return Create<WaterReflectionEffect> (effect => effect.Data.Opacity = 0);
	}

	[TestCaseSource (nameof (CreateNeutralEffects))]
	public void NeutralSettingsChangeNothing (BaseEffect effect)
	{
		// The first effect always removes the colors.
		using ImageSurface source = effect is BlackAndWhitePlusEffect
			? CreateImage ((x, y) => ColorBgra.FromBgr ((byte) (x * 5), (byte) (x * 5), (byte) (x * 5)))
			: CreateColorfulImage ();
		using ImageSurface result = Render (effect, source);

		for (int y = 0; y < HEIGHT; y++)
			for (int x = 0; x < WIDTH; x++)
				AssertClose (Get (result, x, y), Get (source, x, y), tolerance: 2, $"{effect.Name} at {x}, {y}:");
	}

	[Test]
	public void ThresholdHasTwoColors ()
	{
		ThresholdEffect effect = Create<ThresholdEffect> (effect => effect.Data.Limit = 100);
		Assert.That (RenderColor (effect, ColorBgra.FromBgr (99, 99, 99)), Is.EqualTo (ColorBgra.Black));
		Assert.That (RenderColor (effect, ColorBgra.FromBgr (101, 101, 101)), Is.EqualTo (ColorBgra.White));
		Assert.That (RenderColor (effect, ColorBgra.Zero), Is.EqualTo (ColorBgra.Zero));
	}

	[Test]
	public void SwapChannels ()
	{
		SwapChannelsEffect effect = Create<SwapChannelsEffect> (_ => { });
		Assert.That (RenderColor (effect, ColorBgra.FromBgr (10, 20, 30)), Is.EqualTo (ColorBgra.FromBgr (30, 20, 10)));

		effect.Data.Green = SwapChannelsEffect.ChannelSource.InvertedRed;
		Assert.That (RenderColor (effect, ColorBgra.FromBgr (10, 20, 30)), Is.EqualTo (ColorBgra.FromBgr (30, 225, 10)));
	}

	[Test]
	public void ComplementaryColor ()
	{
		ComplementaryColorsEffect effect = Create<ComplementaryColorsEffect> (_ => { });
		AssertClose (RenderColor (effect, red), ColorBgra.FromBgr (255, 255, 0));
		AssertClose (RenderColor (effect, ColorBgra.FromBgr (80, 80, 80)), ColorBgra.FromBgr (80, 80, 80));

		effect.Data.Harmony = ComplementaryColorsEffect.ColorHarmony.FirstTriadic;
		ColorBgra first = RenderColor (effect, red);
		Assert.That (first, Is.EqualTo (green).Or.EqualTo (blue));
	}

	[Test]
	public void HueSaturationPlusOnlyChangesTheChosenColors ()
	{
		HueSaturationPlusEffect effect = Create<HueSaturationPlusEffect> (effect => {
			effect.Data.Range = HueSaturationPlusEffect.ColorRange.Reds;
			effect.Data.Hue = 120;
		});

		AssertClose (RenderColor (effect, red), green);
		AssertClose (RenderColor (effect, blue), blue);
		AssertClose (RenderColor (effect, ColorBgra.FromBgr (90, 90, 90)), ColorBgra.FromBgr (90, 90, 90));
	}

	[Test]
	public void ColorAccentKeepsThePrimaryColor ()
	{
		// The mock palette has black as the primary color, so the option of the effect is used if there is one.
		ColorAccentEffect effect = Create<ColorAccentEffect> (_ => { });
		PropertyInfo color = effect.Data.GetType ().GetProperties ().First (property => property.PropertyType == typeof (Color));
		color.SetValue (effect.Data, new Color (1, 0, 0));

		AssertClose (RenderColor (effect, red), red);
		ColorBgra other = RenderColor (effect, blue);
		Assert.That ((other.R, other.G), Is.EqualTo ((other.G, other.B)));
	}

	[Test]
	public void ColorMatchUsesColorsOfReference ()
	{
		ColorMatchEffect effect = Create<ColorMatchEffect> (_ => { });
		using ImageSurface reference = CreateImage ((x, _) => ColorBgra.FromBgr ((byte) (100 + x), (byte) (60 + x), (byte) (30 + x)));
		using ImageSurface source = CreateImage ((x, y) => ColorBgra.FromBgr ((byte) (x * 5), (byte) (x * 5), (byte) (x * 5)));
		effect.SetReferences (reference, null, null);

		using ImageSurface result = Render (effect, source);
		(double B, double G, double R) actual = GetMean (result);
		(double B, double G, double R) expected = GetMean (reference);
		Assert.That (actual.B, Is.EqualTo (expected.B).Within (4));
		Assert.That (actual.G, Is.EqualTo (expected.G).Within (4));
		Assert.That (actual.R, Is.EqualTo (expected.R).Within (4));

		static (double, double, double) GetMean (ImageSurface image)
		{
			ColorBgra[] colors = image.GetReadOnlyPixelData ().ToArray ();
			return (colors.Average (color => color.B), colors.Average (color => color.G), colors.Average (color => color.R));
		}
	}

	[Test]
	public void AlphaAndGray ()
	{
		AlphaToGrayEffect toGray = Create<AlphaToGrayEffect> (_ => { });
		GrayToAlphaEffect toAlpha = Create<GrayToAlphaEffect> (_ => { });

		foreach (byte alpha in new byte[] { 0, 1, 100, 255 }) {
			ColorBgra gray = RenderColor (toGray, ColorBgra.FromBgra (alpha, 0, 0, alpha));
			Assert.That (gray, Is.EqualTo (ColorBgra.FromBgr (alpha, alpha, alpha)));
			Assert.That (RenderColor (toAlpha, gray), Is.EqualTo (ColorBgra.FromBgra (0, 0, 0, alpha)));
		}
	}

	[Test]
	public void ColorToTransparency ()
	{
		ColorToTransparencyEffect effect = Create<ColorToTransparencyEffect> (_ => { });
		Assert.That (RenderColor (effect, ColorBgra.White), Is.EqualTo (ColorBgra.Zero));
		Assert.That (RenderColor (effect, red), Is.EqualTo (red));
	}

	[Test]
	public void ApplyAlphaMask ()
	{
		ApplyAlphaMaskEffect effect = Create<ApplyAlphaMaskEffect> (_ => { });
		using ImageSurface mask = CreateImage ((x, _) => x < 24 ? ColorBgra.Black : ColorBgra.White);
		using ImageSurface source = CreateImage ((_, _) => red);
		effect.SetImages (new (mask, null));

		using ImageSurface result = Render (effect, source);
		Assert.That (Get (result, 5, 5), Is.EqualTo (ColorBgra.Zero));
		Assert.That (Get (result, 40, 5), Is.EqualTo (red));

		effect.Data.Invert = true;
		using ImageSurface inverted = Render (effect, source);
		Assert.That (Get (inverted, 5, 5), Is.EqualTo (red));
		Assert.That (Get (inverted, 40, 5), Is.EqualTo (ColorBgra.Zero));
	}

	[Test]
	public void ObjectTrailStartsAtObject ()
	{
		ObjectTrailEffect effect = Create<ObjectTrailEffect> (effect => {
			effect.Data.Angle = new (0);
			effect.Data.Length = 10;
			effect.Data.Opacity = 100;
			effect.Data.Fading = 50;
		});
		using ImageSurface source = CreateImage ((x, y) => x is >= 10 and < 20 && y == 8 ? red : ColorBgra.Zero);
		using ImageSurface result = Render (effect, source);

		Assert.That (Get (result, 9, 8), Is.EqualTo (ColorBgra.Zero));
		Assert.That (Get (result, 15, 8), Is.EqualTo (red));
		Assert.That (Get (result, 20, 8).A, Is.EqualTo (242).Within (1));
		Assert.That (Get (result, 29, 8).A, Is.EqualTo (128).Within (1));
		Assert.That (Get (result, 30, 8), Is.EqualTo (ColorBgra.Zero));
		Assert.That (Get (result, 25, 9), Is.EqualTo (ColorBgra.Zero));
	}

	[Test]
	public void WaterReflectionMirrorsImage ()
	{
		WaterReflectionEffect effect = Create<WaterReflectionEffect> (effect => {
			effect.Data.Position = 50;
			effect.Data.WaveHeight = 0;
			effect.Data.Opacity = 100;
			effect.Data.Fading = 0;
			effect.Data.WaterStrength = 0;
		});
		using ImageSurface source = CreateImage ((_, y) => ColorBgra.FromBgr ((byte) (y * 7), 0, 0));
		using ImageSurface result = Render (effect, source);

		for (int y = 0; y < HEIGHT; y++)
			Assert.That (Get (result, 20, y).B, Is.EqualTo (y < HEIGHT / 2 ? y * 7 : (HEIGHT - 1 - y) * 7).Within (4), $"Row {y}");
	}

	[Test]
	public void FeatherSelectionIsStrongestAtTheEdge ()
	{
		FeatherSelectionEffect effect = Create<FeatherSelectionEffect> (effect => effect.Data.Width = 6);
		using ImageSurface source = CreateImage ((_, _) => red);
		using ImageSurface result = Render (effect, source);

		byte[] row = [.. Enumerable.Range (8, 8).Select (x => Get (result, x, 15).A)];
		Assert.That (row, Is.Ordered);
		Assert.That (row[0], Is.LessThan (20));
		Assert.That (row[7], Is.EqualTo (255));
	}

	[Test]
	public void OutlineSelectionDrawsLine ()
	{
		OutlineSelectionEffect effect = Create<OutlineSelectionEffect> (effect => {
			effect.Data.Width = 3;
			effect.Data.Color = new Color (0, 0, 1);
		});
		using ImageSurface source = CreateImage ((_, _) => red);
		using ImageSurface result = Render (effect, source);

		Assert.That (Get (result, 9, 15), Is.EqualTo (blue));
		Assert.That (Get (result, 20, 7), Is.EqualTo (blue));
		Assert.That (Get (result, 20, 15), Is.EqualTo (red));
	}

	[Test]
	public void ContentAwareFillContinuesPattern ()
	{
		// The selected area contains white pixels, which do not exist next to it.
		static ColorBgra GetStripe (int y) => y / 3 % 2 == 0 ? red : blue;
		ContentAwareFillEffect effect = Create<ContentAwareFillEffect> (_ => { });
		using ImageSurface source = CreateImage ((x, y) => IsSelected (x, y) ? ColorBgra.White : GetStripe (y));
		using ImageSurface result = Render (effect, source);

		int correct = 0;
		int count = 0;
		for (int y = 0; y < HEIGHT; y++)
			for (int x = 0; x < WIDTH; x++)
				if (IsSelected (x, y)) {
					count++;
					if (ColorBgra.ColorsWithinTolerance (Get (result, x, y), GetStripe (y), 40))
						correct++;
				}

		Assert.That (correct, Is.GreaterThan (count * 0.95));
	}

	[Test]
	public void SeamCarvingKeepsObjects ()
	{
		// Only the empty columns can be removed without a visible difference.
		SeamCarvingEffect effect = Create<SeamCarvingEffect> (effect => {
			effect.Data.Width = 50;
			effect.Data.Height = 100;
		});
		using ImageSurface source = CreateImage ((x, y) => x is >= 30 and < 40 ? ColorBgra.FromBgr ((byte) (x * 97), (byte) (y * 53), (byte) ((x + y) * 31)) : ColorBgra.White);
		using ImageSurface result = Render (effect, source);

		int start = Enumerable.Range (0, WIDTH).First (x => Get (result, x, 0) == Get (source, 31, 0));
		for (int y = 0; y < HEIGHT; y++)
			for (int x = 31; x < 39; x++)
				Assert.That (Get (result, start + x - 31, y), Is.EqualTo (Get (source, x, y)), $"{x}, {y}");

		// The remaining part of the canvas is empty.
		Assert.That (Get (result, WIDTH - 1, 5), Is.EqualTo (ColorBgra.Zero));
	}

	[Test]
	public void SeamlessTextureHasEqualEdges ()
	{
		SeamlessTextureEffect effect = Create<SeamlessTextureEffect> (_ => { });
		using ImageSurface source = CreateImage ((x, y) => ColorBgra.FromBgr ((byte) (x * 5), (byte) (y * 7), 0));
		using ImageSurface result = Render (effect, source);

		for (int y = 0; y < HEIGHT; y++)
			AssertClose (Get (result, 0, y), Get (result, WIDTH - 1, y), tolerance: 12, $"Row {y}:");
		for (int x = 0; x < WIDTH; x++)
			AssertClose (Get (result, x, 0), Get (result, x, HEIGHT - 1), tolerance: 12, $"Column {x}:");
	}

	[Test]
	public void PerspectiveMovesCorners ()
	{
		PerspectiveEffect effect = Create<PerspectiveEffect> (_ => { });
		PropertyInfo corners = effect.Data.GetType ().GetProperties ().First (property => property.PropertyType == typeof (Quadrilateral));

		// The right side is moved to the middle, so that the image is half as wide.
		corners.SetValue (effect.Data, new Quadrilateral (new (0, 0), new (0.5, 0), new (0.5, 1), new (0, 1)));
		using ImageSurface source = CreateImage ((x, _) => x < 24 ? red : blue);
		using ImageSurface result = Render (effect, source);

		AssertClose (Get (result, 5, 15), red);
		AssertClose (Get (result, 18, 15), blue);
		Assert.That (Get (result, 30, 15), Is.EqualTo (ColorBgra.Zero));
	}

	[Test]
	public void FourColorGradientStartsInTheCorners ()
	{
		FourColorGradientEffect effect = Create<FourColorGradientEffect> (effect => {
			effect.Data.TopLeft = new (1, 0, 0);
			effect.Data.TopRight = new (0, 1, 0);
			effect.Data.BottomLeft = new (0, 0, 1);
			effect.Data.BottomRight = new (1, 1, 1);
		});
		using ImageSurface source = CreateImage ((_, _) => ColorBgra.Zero);
		using ImageSurface result = Render (effect, source);

		AssertClose (Get (result, 0, 0), red, 12);
		AssertClose (Get (result, WIDTH - 1, 0), green, 12);
		AssertClose (Get (result, 0, HEIGHT - 1), blue, 12);
		AssertClose (Get (result, WIDTH - 1, HEIGHT - 1), ColorBgra.White, 12);
	}

	[Test]
	public void ImageFillModes ()
	{
		using ImageSurface source = CreateImage ((_, _) => ColorBgra.Zero);
		FillFromFileEffect effect = Create<FillFromFileEffect> (_ => { });
		effect.Image = CreateImage (8, 6, (x, _) => x < 4 ? red : blue);

		effect.Data.Mode = ImageFillEffect.FillMode.Stretch;
		using ImageSurface stretched = Render (effect, source);
		AssertClose (Get (stretched, 5, 15), red);
		AssertClose (Get (stretched, 40, 15), blue);

		effect.Data.Mode = ImageFillEffect.FillMode.Original;
		using ImageSurface original = Render (effect, source);
		Assert.That (Get (original, 5, 15), Is.EqualTo (ColorBgra.Zero));
		AssertClose (Get (original, 21, 18), red);
		AssertClose (Get (original, 26, 18), blue);

		effect.Data.Mode = ImageFillEffect.FillMode.Tile;
		using ImageSurface tiled = Render (effect, source);
		for (int x = 0; x < WIDTH - 8; x++)
			AssertClose (Get (tiled, x, 15), Get (tiled, x + 8, 15));
	}

	[Test]
	public void ChartEntries ()
	{
		var entries = ChartEffect.ParseEntries ("A: 5\n\n Time 10:30 = 2.5 \nwithout number\n7\nLoss;-3");
		Assert.That (entries, Is.EqualTo (new ChartEffect.Entry[] { new ("A", 5), new ("Time 10:30", 2.5), new ("", 7), new ("Loss", -3) }));
	}

	[TestCase (10, 5, 2)]
	[TestCase (100, 5, 20)]
	[TestCase (101, 5, 25)]
	[TestCase (0.6, 6, 0.1)]
	[TestCase (37, 4, 10)]
	public void ChartGridStep (double range, int maximumLines, double expected)
		=> Assert.That (ChartEffect.GetGridStep (range, maximumLines), Is.EqualTo (expected).Within (1e-9));

	[Test]
	public void ColorSpaces ()
	{
		Random random = new (1);
		for (int i = 0; i < 2000; i++) {
			ColorBgra color = ColorBgra.FromBgra ((byte) random.Next (256), (byte) random.Next (256), (byte) random.Next (256), (byte) random.Next (256));
			AssertClose (HslColor.FromStraight (color).ToStraight (color.A), color);
			AssertClose (OklabColor.ToStraight (OklabColor.FromStraight (color), color.A), color);
		}

		Assert.That (HslColor.FromStraight (green), Is.EqualTo (new HslColor (120, 1, 0.5f)));
		Assert.That (HslColor.GetHueDistance (350, 20), Is.EqualTo (30));
		Assert.That (HslColor.NormalizeHue (-30), Is.EqualTo (330));

		// White has no color in the Oklab color space.
		Vector3 white = OklabColor.FromStraight (ColorBgra.White);
		Assert.That (Vector3.Distance (white, new (1, 0, 0)), Is.LessThan (0.001f));
	}

	[Test]
	public void InnerDistancesAreExact ()
	{
		const int SIZE = 24;
		Random random = new (5);
		float[] shape = [.. Enumerable.Range (0, SIZE * SIZE).Select (_ => random.Next (12) == 0 ? 0f : 1f)];
		float[] result = DistanceMap.GetInnerDistances (shape, SIZE, SIZE, threads: 2);

		for (int i = 0; i < shape.Length; i++) {
			double nearest = Enumerable.Range (0, shape.Length)
				.Where (j => shape[j] == 0)
				.Min (j => Math.Sqrt (Math.Pow (i % SIZE - j % SIZE, 2) + Math.Pow (i / SIZE - j / SIZE, 2)));
			Assert.That (result[i], Is.EqualTo (nearest == 0 ? 0 : nearest - 0.5).Within (1e-3));
		}
	}

	[Test]
	public void ProjectionKeepsCorners ()
	{
		Quadrilateral corners = new (new (3, 4), new (50, 9), new (41, 60), new (-5, 33));
		Projection projection = Projection.FromUnitSquare (corners);
		Projection inverse = projection.Invert ()!;

		for (int i = 0; i < Quadrilateral.CORNER_COUNT; i++) {
			PointD start = Quadrilateral.Full.GetCorner (i);
			PointD moved = projection.Transform (start)!.Value;
			PointD back = inverse.Transform (moved)!.Value;
			Assert.That (moved.Distance (corners.GetCorner (i)), Is.LessThan (1e-9));
			Assert.That (back.Distance (start), Is.LessThan (1e-9));
		}
	}
}
