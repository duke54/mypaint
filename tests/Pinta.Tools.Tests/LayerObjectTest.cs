using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Cairo;
using NUnit.Framework;
using Pinta.Core;

namespace Pinta.Tools.Tests;

/// <summary>
/// Tests the texts and shapes that are edited again.
/// </summary>
[TestFixture]
internal sealed class LayerObjectTest
{
	[OneTimeSetUp]
	public void Init ()
	{
		Cairo.Module.Initialize ();
		PangoCairo.Module.Initialize ();
	}

	private static DocumentSelection CreateClip ()
		=> DocumentSelection.FromPolygons ([
			[DocumentSelection.CreatePolygonPoint (0, 0), DocumentSelection.CreatePolygonPoint (60.5, 0), DocumentSelection.CreatePolygonPoint (0, 70)],
			[DocumentSelection.CreatePolygonPoint (100, 0), DocumentSelection.CreatePolygonPoint (200, 0), DocumentSelection.CreatePolygonPoint (200, 99)],
		]);

	private static TextDrawing CreateText () => new () {
		Content = TextContent.Create ([
			new TextRun ("First \"line\"\n\u00E4\u4E2D ", new () { FontName = "Sans Light", FontSize = 13.7, IsBold = true, IsStruckThrough = true, Color = new Color (0.1, 1 / 3.0, 0.7, 0.9) }),
			new TextRun ("second", new () { FontName = "Serif", FontSize = 20, IsItalic = true, IsUnderlined = true }),
		]),
		Position = new (30, 10),
		Alignment = TextAlignment.Center,
		Style = TextStyle.NormalAndOutline,
		OutlineWidth = 3,
		SecondaryColor = new (0, 1, 0, 0.5),
		FillPattern = HatchPattern.Wave,
		UseAntialiasing = true,
		BlendMode = null,
		Clip = CreateClip (),
	};

	private static ShapeDrawing CreateShape () => new () {
		Shape = BuiltInShapes.All.Single (shape => shape.Id == BuiltInShapes.DEFAULT_ID),
		Box = new ShapeBox (new PointD (50.5, 40), 60, -30, 0.2),
		Style = ShapeFillStyle.Outline,
		OutlineColor = new (1, 0, 0),
		FillColor = new (0, 0, 1, 0.25),
		FillPattern = null,
		HasSwappedColors = true,
		LineWidth = 2,
		DashPattern = "- -",
		CornerSize = 5,
		UseAntialiasing = false,
		BlendMode = BlendMode.Multiply,
		Clip = null,
	};

	private static ImageSurface Draw<TObject> (TObject layerObject) where TObject : class, ILayerObject<TObject>
	{
		ImageSurface surface = CairoExtensions.CreateImageSurface (Format.Argb32, 200, 100);
		using Context g = new (surface);
		layerObject.Clip?.Clip (g);
		layerObject.CreateImage ().Draw (g);
		return surface;
	}

	private static void AssertSameImage<TObject> (TObject actual, TObject expected) where TObject : class, ILayerObject<TObject>
	{
		using ImageSurface first = Draw (actual);
		using ImageSurface second = Draw (expected);
		Assert.That (Utility.GetObjectBounds (second).Width, Is.GreaterThan (10));
		Assert.That (first.GetReadOnlyPixelData ().SequenceEqual (second.GetReadOnlyPixelData ()));
	}

	[Test]
	public void Text_WriteAndParse ([Values] bool hasClip)
	{
		TextDrawing text = CreateText ();

		if (!hasClip)
			text = text with { Clip = null };

		TextDrawing? result = LayerObjectFormat.Parse<TextDrawing> (LayerObjectFormat.Serialize (text));

		Assert.That (result, Is.Not.Null);
		Assert.That (result!.Clip?.SelectionPolygons, Is.EqualTo (text.Clip?.SelectionPolygons));
		Assert.That (result with { Clip = text.Clip }, Is.EqualTo (text));
		AssertSameImage (result, text);
	}

	[Test]
	public void Shape_WriteAndParse ()
	{
		ShapeDrawing shape = CreateShape ();
		ShapeDrawing? result = LayerObjectFormat.Parse<ShapeDrawing> (LayerObjectFormat.Serialize (shape));

		Assert.That (result, Is.EqualTo (shape));
	}

	[Test]
	public void AllShapesCanBeWritten ()
	{
		foreach (ShapeDefinition definition in BuiltInShapes.All) {
			ShapeDrawing shape = CreateShape () with { Shape = definition };
			Assert.That (LayerObjectFormat.Parse<ShapeDrawing> (LayerObjectFormat.Serialize (shape)), Is.EqualTo (shape));
		}
	}

	/// <summary>
	/// The shape file doesn't have to exist on the computer where the image is opened.
	/// </summary>
	[Test]
	public void CustomShapeIsStored ()
	{
		const string FILE = """
			<ps:SimpleGeometryShape xmlns="clr-namespace:PaintDotNet.UI.Media;assembly=PaintDotNet.Framework"
				xmlns:ps="clr-namespace:PaintDotNet.Shapes;assembly=PaintDotNet.Framework"
				DisplayName="Leaf" Geometry="F1 M 0,0 C 10,0 20,10 20,20 L 5.5,20 Z M 4,4 L 8,4 8,8 Z" />
			""";

		ShapeDefinition definition = ShapeFileReader.Read (new MemoryStream (Encoding.UTF8.GetBytes (FILE)), "custom/leaf", "leaf");
		ShapeDrawing shape = CreateShape () with { Shape = definition, Style = ShapeFillStyle.FillAndOutline };
		ShapeDrawing? result = LayerObjectFormat.Parse<ShapeDrawing> (LayerObjectFormat.Serialize (shape));

		Assert.That (result!.Shape.Id, Is.EqualTo ("custom/leaf"));
		Assert.That (result.Shape.Name, Is.EqualTo ("Leaf"));
		Assert.That (result.Shape.Category, Is.EqualTo (ShapeCategory.Custom));
		AssertSameImage (result, shape);
	}

	/// <summary>
	/// The content of files that were saved with version 0.5.0
	/// </summary>
	[Test]
	public void FormatIsStable ()
	{
		const string TEXT = """
			{"content":[{"text":"Abc","format":{"fontName":"Sans","fontSize":12,"isBold":true,"isItalic":false,"isUnderlined":false,"isStruckThrough":false,"color":[1,0,0.5,1]}}],
			"position":[3,-4],"alignment":"Right","style":"Outline","outlineWidth":2,"secondaryColor":[1,1,1,1],"fillPattern":"Cross","useAntialiasing":true,"blendMode":null,"clip":[[0,0,2560,0,0,2560]]}
			""";

		const string SHAPE = """
			{"shape":"rectangle","box":{"center":[10.5,20],"width":7,"height":8,"angle":0},"style":"FillAndOutline","outlineColor":[0,0,0,1],"fillColor":[1,1,1,1],
			"fillPattern":null,"hasSwappedColors":false,"lineWidth":3,"dashPattern":"-","cornerSize":10,"useAntialiasing":true,"blendMode":"Multiply","clip":null}
			""";

		TextDrawing text = LayerObjectFormat.Parse<TextDrawing> (TEXT)!;
		Assert.That (text.Content.Text, Is.EqualTo ("Abc"));
		Assert.That (text.Content.Runs[0].Format, Is.EqualTo (new TextFormat { FontName = "Sans", FontSize = 12, IsBold = true, Color = new Color (1, 0, 0.5) }));
		Assert.That (text.Position, Is.EqualTo (new PointI (3, -4)));
		Assert.That (text.Clip!.SelectionPolygons[0][1], Is.EqualTo (DocumentSelection.CreatePolygonPoint (10, 0)));

		ShapeDrawing shape = LayerObjectFormat.Parse<ShapeDrawing> (SHAPE)!;
		Assert.That (shape.Shape.Id, Is.EqualTo ("rectangle"));
		Assert.That (shape.Box, Is.EqualTo (new ShapeBox (new PointD (10.5, 20), 7, 8, 0)));

		// The names of the properties are the same when a file is saved.
		Assert.That (LayerObjectFormat.Serialize (text), Is.EqualTo (TEXT.ReplaceLineEndings (string.Empty)));
		Assert.That (LayerObjectFormat.Serialize (shape), Is.EqualTo (SHAPE.ReplaceLineEndings (string.Empty)));
	}

	[Test]
	public void InvalidDataIsIgnored ()
	{
		string text = LayerObjectFormat.Serialize (CreateText ());
		string shape = LayerObjectFormat.Serialize (CreateShape ());

		string[] texts = [
			"", "null", "{}", "[]", "x", shape,
			text.Replace ("\"fontSize\":20", "\"fontSize\":1e9"),
			text.Replace ("\"fontSize\":20", "\"fontSize\":0"),
			text.Replace ("\"position\":[30,10]", "\"position\":[30]"),
			text.Replace ("\"position\":[30,10]", "\"position\":null"),
			text.Replace ("\"fontName\":\"Serif\"", "\"fontName\":null"),
			text.Replace ("\"secondaryColor\":[0,", "\"secondaryColor\":[7,"),
			text.Replace ("\"Center\"", "\"Somewhere\""),
			text.Replace ("\"Center\"", "77"),
			text.Replace ("\"outlineWidth\":3", "\"outlineWidth\":-3"),
			text[..^5],
		];

		foreach (string changed in texts) {
			Assert.That (changed, Is.Not.EqualTo (text));
			Assert.That (LayerObjectFormat.Parse<TextDrawing> (changed), Is.Null, changed);
		}

		string[] shapes = [
			"null", "{}", text,
			shape.Replace ("\"rectangle\"", "\"unknown\""),
			shape.Replace ("\"rectangle\"", "null"),
			shape.Replace ("\"rectangle\"", "{\"id\":\"a\",\"name\":\"b\",\"fillRule\":\"EvenOdd\",\"figures\":[null]}"),
			shape.Replace ("\"rectangle\"", "{\"id\":\"a\",\"name\":\"b\",\"fillRule\":\"EvenOdd\",\"figures\":[{\"start\":[0,0]}]}"),
			shape.Replace ("\"lineWidth\":2", "\"lineWidth\":2000000"),
			shape.Replace ("\"width\":60", "\"width\":1e300"),
			shape.Replace ("\"dashPattern\":\"- -\"", "\"dashPattern\":null"),
		];

		foreach (string changed in shapes) {
			Assert.That (changed, Is.Not.EqualTo (shape));
			Assert.That (LayerObjectFormat.Parse<ShapeDrawing> (changed), Is.Null, changed);
		}
	}

	private static UserLayer CreateLayer<TObject> (TObject? layerObject) where TObject : class, ILayerObject<TObject>
	{
		if (layerObject is null)
			return new UserLayer (CairoExtensions.CreateImageSurface (Format.Argb32, 200, 100));

		UserLayer layer = new (Draw (layerObject));
		layer.SetContent (TObject.Kind, LayerObjectFormat.Serialize (layerObject));
		return layer;
	}

	private static int[] FindShapes (PointI point, params UserLayer[] layers)
		=> [.. LayerObjectFinder.Find<ShapeDrawing> (layers, point).Select (found => found.LayerIndex)];

	[Test]
	public void FindObjects ()
	{
		UserLayer empty = CreateLayer<TextDrawing> (null);
		UserLayer text = CreateLayer (CreateText ());
		UserLayer lower = CreateLayer (CreateShape ());
		UserLayer upper = CreateLayer (CreateShape () with { LineWidth = 5 });
		PointI point = new (50, 40);

		Assert.That (FindShapes (point, empty, lower, text, upper), Is.EqualTo (new[] { 3, 1 }));

		PlacedLayerObject<TextDrawing> found = LayerObjectFinder.Find<TextDrawing> ([empty, lower, text, upper], point).Single ();
		Assert.That (found.LayerIndex, Is.EqualTo (2));
		Assert.That (found.Object.Content, Is.EqualTo (CreateText ().Content));

		upper.Hidden = true;
		Assert.That (FindShapes (point, empty, lower, text, upper), Is.EqualTo (new[] { 1 }));

		// A layer without a text or shape covers the lower ones only where it is opaque.
		using (Context g = new (empty.Surface))
			g.FillRectangle (new RectangleD (45, 35, 10, 10), new Color (0, 0, 0));

		Assert.That (FindShapes (point, lower, empty), Is.Empty);
		Assert.That (FindShapes (new (56, 40), lower, empty), Is.EqualTo (new[] { 0 }));
		Assert.That (FindShapes (new (-10, 400), lower, empty), Is.EqualTo (new[] { 0 }));

		empty.Opacity = 0.9;
		Assert.That (FindShapes (point, lower, empty), Is.EqualTo (new[] { 0 }));
	}

	/// <summary>
	/// A layer can be moved, and its blend mode can be changed in the properties of the layer.
	/// </summary>
	[Test]
	public void FoundObjectHasCurrentPosition ()
	{
		TextDrawing text = CreateText ();
		UserLayer layer = CreateLayer (text);
		layer.BlendMode = BlendMode.Screen;
		layer.ResizeCanvas (new Size (220, 130), Anchor.SE);

		TextDrawing found = LayerObjectFinder.Find<TextDrawing> ([layer], PointI.Zero).Single ().Object;

		Assert.That (found.Position, Is.EqualTo (new PointI (50, 40)));
		Assert.That (found.BlendMode, Is.EqualTo (BlendMode.Screen));

		layer.BlendMode = BlendMode.Normal;
		Assert.That (LayerObjectFinder.Find<TextDrawing> ([layer], PointI.Zero).Single ().Object.BlendMode, Is.Null);

		Assert.That (found.Clip!.SelectionPolygons[0][1], Is.EqualTo (DocumentSelection.CreatePolygonPoint (80.5, 30)));

		ShapeDrawing shape = CreateShape ();
		layer = CreateLayer (shape);
		layer.Crop (new RectangleI (45, 5, 100, 50), null);

		ShapeDrawing foundShape = LayerObjectFinder.Find<ShapeDrawing> ([layer], PointI.Zero).Single ().Object;
		Assert.That (foundShape, Is.EqualTo (shape with { Box = shape.Box with { Center = new (5.5, 35) }, BlendMode = BlendMode.Normal }));
	}

	[Test]
	public void ShapeContainsPoints ()
	{
		ShapeDrawing shape = CreateShape () with { Box = ShapeBox.FromPoints (new (10, 10), new (50, 30)) };

		foreach (ShapeFillStyle style in Enum.GetValues<ShapeFillStyle> ()) {
			Assert.That ((shape with { Style = style }).Contains (new PointD (30, 20)));
			Assert.That ((shape with { Style = style }).Contains (new PointD (30, 35)), Is.False);
		}

		ShapeDrawing ellipse = shape with { Shape = BuiltInShapes.All.Single (s => s.Id == "ellipse") };
		Assert.That (ellipse.Contains (new PointD (30, 20)));
		Assert.That (ellipse.Contains (new PointD (11, 11)), Is.False);
	}

	[Test]
	public void TextContainsPoints ()
	{
		TextDrawing text = CreateText () with { Alignment = TextAlignment.Left };
		int height = text.CreateLayout ().Bounds.Height;

		Assert.That (text.Contains (new PointI (30, 10)));
		Assert.That (text.Contains (new PointI (33, 10 + height - 1)));
		Assert.That (text.Contains (new PointI (33, 10 + height + 5)), Is.False);
		Assert.That (text.Contains (new PointI (20, 15)), Is.False);
	}

	[Test]
	public void HasPixelsNear ()
	{
		using ImageSurface surface = CairoExtensions.CreateImageSurface (Format.Argb32, 20, 10);
		using (Context g = new (surface))
			g.FillRectangle (new RectangleD (5, 5, 1, 1), new Color (0, 0, 0, 0.1));

		Assert.That (LayerObjectFinder.HasPixelsNear (surface, new (5, 5), 0));
		Assert.That (LayerObjectFinder.HasPixelsNear (surface, new (8, 8), 3));
		Assert.That (LayerObjectFinder.HasPixelsNear (surface, new (9, 5), 3), Is.False);
		Assert.That (LayerObjectFinder.HasPixelsNear (surface, new (-2, 5), 7));
		Assert.That (LayerObjectFinder.HasPixelsNear (surface, new (500, 5), 7), Is.False);
	}
}
