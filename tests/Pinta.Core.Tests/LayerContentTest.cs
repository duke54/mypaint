using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cairo;
using ClipperLib;
using NUnit.Framework;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class LayerContentTest
{
	private const string KIND = "test";

	[OneTimeSetUp]
	public void Init ()
	{
		Cairo.Module.Initialize ();
		Gdk.Module.Initialize ();
	}

	private static UserLayer CreateLayer (int width, int height)
		=> new (CairoExtensions.CreateImageSurface (Format.Argb32, width, height));

	private static void Draw (UserLayer layer, double x, double y, double width, double height, Color color)
	{
		using Context g = new (layer.Surface);
		g.FillRectangle (new RectangleD (x, y, width, height), color);
	}

	/// <summary>
	/// The visible area is (10, 20) to (22, 29), and contains pixels with different colors and opacities.
	/// </summary>
	private static UserLayer CreateLayerWithContent (string data = "a")
	{
		UserLayer layer = CreateLayer (50, 40);
		Draw (layer, 10, 20.25, 12, 8, new Color (1, 0, 0));
		Draw (layer, 13, 23, 3.5, 5, new Color (0, 0.5, 1, 0.3));
		layer.SetContent (KIND, data);
		return layer;
	}

	private static void AssertContent (UserLayer layer, string data, int x, int y)
	{
		Assert.That (layer.FindContent (), Is.Not.Null);
		LayerContentMatch match = layer.FindContent ()!.Value;
		Assert.That (match.Content.Kind, Is.EqualTo (KIND));
		Assert.That (match.Content.Data, Is.EqualTo (data));
		Assert.That (match.Offset, Is.EqualTo (new PointI (x, y)));
	}

	[Test]
	public void ContentIsFound ()
	{
		UserLayer layer = CreateLayerWithContent ();
		AssertContent (layer, "a", 0, 0);
		Assert.That (layer.FindContent ()!.Value.VisibleArea, Is.EqualTo (new RectangleI (10, 20, 12, 9)));
	}

	[Test]
	public void EmptyLayerHasNoContent ()
	{
		UserLayer layer = CreateLayer (5, 5);
		Assert.That (layer.FindContent (), Is.Null);
		layer.SetContent (KIND, "a");
		Assert.That (layer.FindContent (), Is.Null);
	}

	/// <summary>
	/// The content can't be edited as long as there are other changes, but again after an undo.
	/// </summary>
	[Test]
	public void OtherChanges ([Values (0.02, 1)] double alpha, [Values (11, 0, 45)] int x)
	{
		UserLayer layer = CreateLayerWithContent ();
		ImageSurface before = layer.Surface.Clone ();

		Draw (layer, x, 21, 1, 1, new Color (0, 1, 0, alpha));
		Assert.That (layer.FindContent (), Is.Null);

		layer.Surface = before;
		AssertContent (layer, "a", 0, 0);
	}

	[Test]
	public void MovedPixels ()
	{
		UserLayer layer = CreateLayerWithContent ();
		ImageSurface moved = CairoExtensions.CreateImageSurface (Format.Argb32, 50, 40);

		using (Context g = new (moved)) {
			g.SetSourceSurface (layer.Surface, -10, 3);
			g.Paint ();
		}

		layer.Surface = moved;
		AssertContent (layer, "a", -10, 3);
	}

	[Test]
	public void Crop_WithinTheArea ()
	{
		UserLayer layer = CreateLayerWithContent ();
		layer.Crop (new RectangleI (5, 6, 30, 30), null);
		AssertContent (layer, "a", -5, -6);
	}

	/// <summary>
	/// The complete text is available again if a part of it is cut off.
	/// </summary>
	[Test]
	public void Crop_CutsPixels ([Values] bool hasSelection)
	{
		RectangleI area = new (14, 6, 20, 19);
		DocumentSelection? selection = null;

		if (hasSelection) {
			selection = new ();
			selection.CreateRectangleSelection (area.ToDouble ());
		}

		UserLayer layer = CreateLayerWithContent ();
		ImageSurface before = layer.Surface;

		layer.Crop (area, selection);
		AssertContent (layer, "a", -14, -6);

		// The image becomes larger again.
		layer.ResizeCanvas (new Size (60, 60), Anchor.SE);
		AssertContent (layer, "a", -14 + 40, -6 + 41);

		layer.Surface = before;
		AssertContent (layer, "a", 0, 0);
	}

	[Test]
	public void Crop_WithOtherForm ()
	{
		DocumentSelection selection = new ();
		selection.CreateEllipseSelection (new RectangleD (8, 18, 16, 12));

		UserLayer layer = CreateLayerWithContent ();
		layer.Crop (new RectangleI (8, 18, 16, 12), selection);
		Assert.That (layer.FindContent (), Is.Null);
	}

	[Test]
	public void ResizeCanvas ([Values] Anchor anchor)
	{
		UserLayer layer = CreateLayerWithContent ();
		layer.ResizeCanvas (new Size (65, 57), anchor);

		RectangleI area = layer.FindContent ()!.Value.VisibleArea;
		AssertContent (layer, "a", area.X - 10, area.Y - 20);

		// A part is cut off, and the previous position remains known.
		layer.ResizeCanvas (new Size (area.X + 4, area.Y + 6), Anchor.NW);
		AssertContent (layer, "a", area.X - 10, area.Y - 20);
	}

	[Test]
	public void OlderVersionsAreLimited ()
	{
		UserLayer layer = CreateLayer (50, 1);
		List<ImageSurface> versions = [];

		for (int i = 0; i < 30; i++) {
			Draw (layer, i, 0, 1, 1, new Color (1, 0, 0));
			layer.SetContent (KIND, i.ToString ());
			versions.Add (layer.Surface.Clone ());
		}

		for (int i = 0; i < 30; i++) {
			layer.Surface = versions[i];
			if (i >= 10)
				AssertContent (layer, i.ToString (), 0, 0);
			else
				Assert.That (layer.FindContent (), Is.Null);
		}
	}

	[Test]
	public void NewestContentWins ()
	{
		UserLayer layer = CreateLayerWithContent ();
		layer.SetContent (KIND, "b");
		AssertContent (layer, "b", 0, 0);
	}

	/// <summary>
	/// The value is stored in files, so later versions of the application have to calculate the same one.
	/// </summary>
	[Test]
	public void FingerprintIsStable ()
	{
		using ImageSurface image = CairoExtensions.CreateImageSurface (Format.Argb32, 9, 7);
		Span<ColorBgra> pixels = image.GetPixelData ();

		for (int y = 2; y < 5; y++)
			for (int x = 1; x < 6; x++)
				pixels[y * 9 + x] = ColorBgra.FromBgra ((byte) x, (byte) y, (byte) (x * y), 200);

		image.MarkDirty ();

		Assert.That (PixelFingerprint.Calculate (image), Is.EqualTo ((new RectangleI (1, 2, 5, 3), "e3f8a579d480a4d3")));
	}

	[Test]
	public void WriteAndParse ()
	{
		LayerContent content = new ("text", "{ \"a\": \"\u00E4\n<\u4E2D>\" }", -5, 7, "0123");
		Assert.That (LayerContent.Parse (content.Serialize ()), Is.EqualTo (content));

		foreach (string? text in new[] { null, "", "x", "null", "{}", "[]", "{\"Kind\":\"text\"}", "{\"Kind\":1}" })
			Assert.That (LayerContent.Parse (text), Is.Null, text);
	}

	/// <summary>
	/// Files contain colors with straight alpha. All possible pixels have to be the same after they have been converted twice,
	/// because the content would not be found otherwise.
	/// </summary>
	[Test]
	public void AllPixelsSurviveTheConversion ([Values] bool usePixbuf)
	{
		using ImageSurface image = CairoExtensions.CreateImageSurface (Format.Argb32, 256, 256);
		Span<ColorBgra> pixels = image.GetPixelData ();

		for (int alpha = 0; alpha < 256; alpha++)
			for (int color = 0; color <= alpha; color++)
				pixels[alpha * 256 + color] = ColorBgra.FromBgra ((byte) color, (byte) (alpha - color), (byte) (color / 2), (byte) alpha);

		image.MarkDirty ();

		using ImageSurface result = CairoExtensions.CreateImageSurface (Format.Argb32, 256, 256);

		if (usePixbuf) {
			// This is used for OpenRaster files.
			using GdkPixbuf.Pixbuf pixbuf = image.ToPixbuf ();
			using Context g = new (result);
			g.DrawPixbuf (pixbuf, PointD.Zero);
		} else {
			ColorBgra[] straight = PixelConversion.ToStraightAlpha (image);
			Span<ColorBgra> destination = result.GetPixelData ();
			for (int i = 0; i < straight.Length; i++)
				destination[i] = straight[i].ToPremultipliedAlpha ();
			result.MarkDirty ();
		}

		Assert.That (result.GetReadOnlyPixelData ().SequenceEqual (image.GetReadOnlyPixelData ()));
	}

	[Test]
	public void PaintDotNetFileKeepsMetadata ()
	{
		KeyValuePair<string, string>[] metadata = [new ("$user.Test", "\u00E4\u4E2D \"<>\n"), new ("b", new string ('x', 100_000))];

		PdnImage image = new (
			new Size (3, 2),
			[
				new PdnLayer ("1", true, true, 255, BlendMode.Normal, new ColorBgra[6]),
				new PdnLayer ("2", true, false, 255, BlendMode.Normal, new ColorBgra[6]) { Metadata = [.. metadata] },
				new PdnLayer ("3", true, false, 255, BlendMode.Normal, new ColorBgra[6]),
				new PdnLayer ("4", true, false, 255, BlendMode.Normal, new ColorBgra[6]) { Metadata = [metadata[0]] },
			],
			[new ("document", "value")]);

		using MemoryStream stream = new ();
		PdnWriter.Write (stream, image, []);
		stream.Position = 0;
		PdnImage result = PdnReader.Read (stream);

		Assert.That (result.Metadata, Is.EqualTo (image.Metadata));
		Assert.That (result.Layers.Select (layer => layer.Metadata.ToArray ()), Is.EqualTo (image.Layers.Select (layer => layer.Metadata.ToArray ())));
	}

	[Test]
	public void SelectionIsRectangle ()
	{
		RectangleI area = new (3, 4, 10, 5);

		DocumentSelection selection = new ();
		selection.CreateRectangleSelection (area.ToDouble ());
		Assert.That (selection.IsRectangle (area));
		Assert.That (selection.IsRectangle (new RectangleI (3, 4, 10, 6)), Is.False);

		DocumentSelection moved = selection.Move (new PointI (-2, 7));
		Assert.That (moved.IsRectangle (new RectangleI (1, 11, 10, 5)));

		// A triangle
		IntPoint Point (int x, int y) => DocumentSelection.CreatePolygonPoint (x, y);
		selection = DocumentSelection.FromPolygons ([[Point (3, 4), Point (13, 4), Point (13, 9), Point (3, 4)]]);
		Assert.That (selection.IsRectangle (area), Is.False);
	}
}
