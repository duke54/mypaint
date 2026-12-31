using System;
using System.Linq;
using Cairo;
using NUnit.Framework;
using Pinta.Core;

namespace Pinta.Tools.Tests;

/// <summary>
/// Tests the texts and shapes that don't have their own layer.
/// </summary>
[TestFixture]
internal sealed class SharedLayerTest
{
	private const int WIDTH = 400;
	private const int HEIGHT = 300;

	[OneTimeSetUp]
	public void Init ()
	{
		Cairo.Module.Initialize ();
		PangoCairo.Module.Initialize ();
	}

	private static ShapeDrawing CreateShape () => new () {
		Shape = BuiltInShapes.All.Single (shape => shape.Id == BuiltInShapes.DEFAULT_ID),
		Box = new ShapeBox (new PointD (100, 80), 60, 40, 0),
		Style = ShapeFillStyle.FillAndOutline,
		OutlineColor = new (1, 0, 0, 0.5),
		FillColor = new (0, 0, 1, 0.25),
		FillPattern = null,
		HasSwappedColors = false,
		LineWidth = 4,
		DashPattern = "-",
		CornerSize = 0,
		UseAntialiasing = false,
		BlendMode = BlendMode.Normal,
		Clip = null,
	};

	private static TextDrawing CreateText () => new () {
		Content = TextContent.Create ([
			new TextRun ("First ", new () { FontName = "Sans", FontSize = 20, Color = new Color (0, 0.5, 0, 0.5) }),
			new TextRun ("second", new () { FontName = "Serif", FontSize = 30, Color = new Color (1, 0, 0) }),
		]),
		Position = new (30, 10),
		Alignment = TextAlignment.Left,
		Style = TextStyle.NormalAndOutline,
		OutlineWidth = 3,
		SecondaryColor = new (0, 1, 0, 0.5),
		FillPattern = HatchPattern.Wave,
		UseAntialiasing = true,
		BlendMode = BlendMode.Normal,
		Clip = null,
	};

	private static ImageSurface CreateSurface ()
		=> CairoExtensions.CreateImageSurface (Format.Argb32, WIDTH, HEIGHT);

	/// <summary>
	/// Creates a layer with different colors and transparent parts.
	/// </summary>
	private static ImageSurface CreateContent ()
	{
		ImageSurface result = CreateSurface ();
		Span<ColorBgra> pixels = result.GetPixelData ();
		Random random = new (5);

		for (int i = 0; i < pixels.Length; i++) {
			byte alpha = (byte) (i % WIDTH < 90 ? 0 : i % WIDTH < 110 ? 128 : 255);
			pixels[i] = ColorBgra.FromBgra ((byte) random.Next (alpha + 1), (byte) random.Next (alpha + 1), (byte) random.Next (alpha + 1), alpha);
		}

		result.MarkDirty ();
		return result;
	}

	private static bool AreEqual (ImageSurface first, ImageSurface second)
		=> first.GetReadOnlyPixelData ().SequenceEqual (second.GetReadOnlyPixelData ());

	private static int GetMaximumDifference (ImageSurface first, ImageSurface second)
	{
		ReadOnlySpan<ColorBgra> a = first.GetReadOnlyPixelData ();
		ReadOnlySpan<ColorBgra> b = second.GetReadOnlyPixelData ();
		int result = 0;

		for (int i = 0; i < a.Length; i++)
			for (int channel = 0; channel < 4; channel++)
				result = Math.Max (result, Math.Abs (a[i][channel] - b[i][channel]));

		return result;
	}

	[Test]
	public void OtherContentIsRestored ()
	{
		using ImageSurface original = CreateContent ();
		using ImageSurface surface = original.Clone ();
		SharedLayer layer = new (surface);

		Assert.That (layer.IsEmpty, Is.False);

		layer.Restore (surface);
		Assert.That (AreEqual (surface, original));

		// The shape is moved so far that the copy of the content has to be enlarged, also past the edges of the image.
		PointD[] centers = [new (100, 80), new (110, 85), new (395, 290), new (-10, 5), new (200, 150)];

		foreach (PointD center in centers) {

			ShapeDrawing shape = CreateShape () with { Box = new ShapeBox (center, 60, 40, 0) };
			layer.Draw (surface, shape);
			Assert.That (AreEqual (surface, original), Is.False);

			// The previous shape must not be visible anymore.
			using ImageSurface expected = original.Clone ();
			new SharedLayer (expected).Draw (expected, shape);
			Assert.That (AreEqual (surface, expected));
		}

		layer.Restore (surface);
		Assert.That (AreEqual (surface, original));
	}

	[Test]
	public void ObjectOutsideOfImageIsIgnored ()
	{
		using ImageSurface original = CreateContent ();
		using ImageSurface surface = original.Clone ();

		RectangleI area = new SharedLayer (surface).Draw (surface, CreateShape () with { Box = new ShapeBox (new PointD (-500, 80), 60, 40, 0) });

		Assert.That (area.IsEmpty);
		Assert.That (AreEqual (surface, original));
	}

	/// <summary>
	/// The image must look the same with and without an own layer for the object.
	/// </summary>
	[Test]
	public void LooksLikeOwnLayer (
		[Values] bool isText,
		[Values (BlendMode.Normal, BlendMode.Multiply, BlendMode.Difference)] BlendMode mode,
		[Values] bool hasClip)
	{
		DocumentSelection? clip = hasClip
			? DocumentSelection.FromPolygons ([[
				DocumentSelection.CreatePolygonPoint (0, 0),
				DocumentSelection.CreatePolygonPoint (120, 0),
				DocumentSelection.CreatePolygonPoint (120, 85),
				DocumentSelection.CreatePolygonPoint (0, 85),
			]])
			: null;

		if (isText)
			Check (CreateText () with { BlendMode = mode, Clip = clip });
		else
			Check (CreateShape () with { BlendMode = mode, Clip = clip });

		void Check<TObject> (TObject layerObject) where TObject : class, ILayerObject<TObject>
		{
			using ImageSurface original = CreateContent ();
			using ImageSurface shared = original.Clone ();
			new SharedLayer (shared).Draw (shared, layerObject);

			// Cairo rounds the positions of some characters differently if there is a clip region while the text is drawn.
			using ImageSurface unclipped = CreateSurface ();
			using (Context g = new (unclipped))
				layerObject.CreateImage ().Draw (g);

			using ImageSurface own = CreateSurface ();
			using (Context g = new (own)) {
				layerObject.Clip?.Clip (g);
				g.SetSourceSurface (unclipped, 0, 0);
				g.Paint ();
			}

			using ImageSurface expected = original.Clone ();
			using (Context g = new (expected))
				g.BlendSurface (own, mode);

			Assert.That (GetMaximumDifference (shared, original), Is.GreaterThan (50));
			Assert.That (GetMaximumDifference (shared, expected), Is.LessThanOrEqualTo (1));
		}
	}

	/// <summary>
	/// Without a blend mode, the pixels are replaced by the color of the object, also if it is transparent.
	/// </summary>
	[Test]
	public void ObjectReplacesContent ()
	{
		using ImageSurface original = CreateContent ();
		using ImageSurface surface = original.Clone ();

		new SharedLayer (surface).Draw (surface, CreateShape () with {
			Style = ShapeFillStyle.Fill,
			OutlineColor = new (0, 0, 1, 0.4),
			BlendMode = null,
		});

		Assert.That (surface.GetColorBgra (new PointI (100, 80)), Is.EqualTo (ColorBgra.FromBgra (102, 0, 0, 102)));
		Assert.That (surface.GetColorBgra (new PointI (80, 80)), Is.EqualTo (ColorBgra.FromBgra (102, 0, 0, 102)));
		Assert.That (surface.GetColorBgra (new PointI (140, 80)), Is.EqualTo (original.GetColorBgra (new PointI (140, 80))));
	}

	[Test]
	public void OpaqueCopyCoversSamePixels ()
	{
		TextDrawing text = CreateText ().MakeOpaque ();

		Assert.That (text.Content.Text, Is.EqualTo (CreateText ().Content.Text));
		Assert.That (text.Content.Runs.All (run => run.Format.Color.A == 1));
		Assert.That (text.SecondaryColor.A, Is.EqualTo (1));
		Assert.That (text.CreateImage ().Area, Is.EqualTo (CreateText ().CreateImage ().Area));
	}

	/// <summary>
	/// An object on an empty layer can be edited again at any time, so it must have the same pixels as one with its own layer.
	/// </summary>
	[Test]
	public void EmptyLayer ([Values] bool hasBlendMode)
	{
		using ImageSurface surface = CreateSurface ();
		SharedLayer layer = new (surface);

		Assert.That (layer.IsEmpty);

		TextDrawing text = CreateText () with { BlendMode = hasBlendMode ? BlendMode.Normal : null };
		layer.Draw (surface, text);

		using ImageSurface expected = CreateSurface ();
		using (Context g = new (expected))
			text.CreateImage ().Draw (g);

		Assert.That (GetMaximumDifference (surface, expected), Is.LessThanOrEqualTo (1));
		Assert.That (new SharedLayer (surface).IsEmpty, Is.False);
	}
}
