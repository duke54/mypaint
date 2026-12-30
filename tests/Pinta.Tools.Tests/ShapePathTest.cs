using System;
using System.IO;
using System.Linq;
using System.Text;
using Cairo;
using NUnit.Framework;
using Pinta.Core;

namespace Pinta.Tools.Tests;

[TestFixture]
internal sealed class ShapePathTest
{
	private const double TOLERANCE = 1e-6;

	[OneTimeSetUp]
	public void Init ()
	{
		Module.Initialize ();
	}

	private static void AssertPoint (PointD actual, double x, double y, double tolerance = TOLERANCE)
	{
		Assert.That (actual.X, Is.EqualTo (x).Within (tolerance));
		Assert.That (actual.Y, Is.EqualTo (y).Within (tolerance));
	}

	private static void AssertBounds (ShapePath path, double x, double y, double width, double height, double tolerance = 0.05)
	{
		RectangleD b = path.Bounds;
		Assert.That (b.X, Is.EqualTo (x).Within (tolerance));
		Assert.That (b.Y, Is.EqualTo (y).Within (tolerance));
		Assert.That (b.Width, Is.EqualTo (width).Within (tolerance));
		Assert.That (b.Height, Is.EqualTo (height).Within (tolerance));
	}

	// All of these texts describe the same square.
	[TestCase ("M 10,20 L 30,20 L 30,40 L 10,40 Z")]
	[TestCase ("M10 20 30 20 30 40 10 40z")]
	[TestCase ("m10,20h20v20h-20z")]
	[TestCase ("M10,20H30V40H10Z")]
	[TestCase ("F1 M 1e1,2.0E+1 l 20-0 0,20-20 0 Z")]
	public void ParseLines (string text)
	{
		ShapePath path = ShapePathParser.Parse (text);

		ShapeFigure figure = path.Figures.Single ();
		Assert.That (figure.IsClosed, Is.True);
		AssertPoint (figure.Start, 10, 20);
		AssertPoint (figure.Segments[0].End, 30, 20);
		AssertPoint (figure.Segments[1].End, 30, 40);
		AssertPoint (figure.Segments[2].End, 10, 40);
	}

	[Test]
	public void ParseFillRule ()
	{
		Assert.That (ShapePathParser.Parse ("M0,0L1,1").FillRule, Is.EqualTo (FillRule.EvenOdd));
		Assert.That (ShapePathParser.Parse ("F0 M0,0L1,1").FillRule, Is.EqualTo (FillRule.EvenOdd));
		Assert.That (ShapePathParser.Parse ("F1M0,0L1,1").FillRule, Is.EqualTo (FillRule.Winding));
	}

	[Test]
	public void RelativeCommandAfterCloseStartsAtTheFirstPoint ()
	{
		ShapePath path = ShapePathParser.Parse ("M 10,10 h 5 v 5 z l -5,0 m 1,2 l 1,0");

		Assert.That (path.Figures, Has.Length.EqualTo (3));
		AssertPoint (path.Figures[1].Start, 10, 10);
		AssertPoint (path.Figures[1].Segments[0].End, 5, 10);
		AssertPoint (path.Figures[2].Start, 6, 12);
	}

	[Test]
	public void SmoothCurvesMirrorTheLastControlPoint ()
	{
		ShapePath cubic = ShapePathParser.Parse ("M 0,0 C 0,10 10,10 10,0 S 20,-10 20,0 S 25,5 30,0 L 31,0 S 35,5 40,0");

		AssertPoint (cubic.Figures[0].Segments[1].Control1, 10, -10);
		AssertPoint (cubic.Figures[0].Segments[2].Control1, 20, 10);
		AssertPoint (cubic.Figures[0].Segments[4].Control1, 31, 0);

		ShapePath quadratic = ShapePathParser.Parse ("M 0,0 Q 5,9 10,0 T 20,0");

		// The control point is (15, -9), and the cubic curve has two thirds of the distance to it.
		AssertPoint (quadratic.Figures[0].Segments[1].Control1, 10 + 5 * 2.0 / 3, -6);
		AssertPoint (quadratic.Figures[0].Segments[1].Control2, 20 - 5 * 2.0 / 3, -6);
	}

	[TestCase ("M 0,0 A 10,10 0 0 1 20,0", 0, -10, 20, 10)] // upper half
	[TestCase ("M 0,0 A 10,10 0 0 0 20,0", 0, 0, 20, 10)] // lower half
	[TestCase ("M 0,0 a10 10 0 1110 10", 0, -10, 20, 20)] // three quarters, with flags that are not separated
	[TestCase ("M 0,0 A 1,1 0 0 1 20,0", 0, -10, 20, 10)] // the radius is too small
	[TestCase ("M 0,0 A 10,5 90 0 1 10,0", 0, -10, 10, 10)] // rotated by a quarter
	[TestCase ("M 0,0 A 0,5 0 0 1 10,0", 0, 0, 10, 0)] // line
	public void ParseArc (string text, double x, double y, double width, double height)
	{
		AssertBounds (ShapePathParser.Parse (text), x, y, width, height);
	}

	[TestCase ("")]
	[TestCase ("M")]
	[TestCase ("M 0,0 L 10")]
	[TestCase ("L 0,0")]
	[TestCase ("M 0,0 X 5,5")]
	[TestCase ("M 0,0 L 10,10 ?")]
	[TestCase ("M 0,0 L 1e999,0")]
	[TestCase ("M 0,0 A 1,1 0 2 1 5,5")]
	public void RejectInvalidPath (string text)
	{
		if (text.Length == 0)
			Assert.That (ShapePathParser.Parse (text).Figures, Is.Empty);
		else
			Assert.Throws<FormatException> (() => ShapePathParser.Parse (text));
	}

	[Test]
	public void BoundsIncludeOnlyTheCurve ()
	{
		// The control points are outside of the curve.
		AssertBounds (ShapePathParser.Parse ("M 0,0 C 0,40 40,40 40,0"), 0, 0, 40, 30, 1e-6);
	}

	[Test]
	public void ThereAre29Shapes ()
	{
		Assert.That (BuiltInShapes.All, Has.Length.EqualTo (29));
		Assert.That (BuiltInShapes.All.Select (s => s.Id).Distinct ().Count (), Is.EqualTo (29));
		Assert.That (BuiltInShapes.All.Select (s => s.Name).Distinct ().Count (), Is.EqualTo (29));
		Assert.That (BuiltInShapes.All.Count (s => s.UsesCornerSize), Is.EqualTo (2));
		Assert.That (BuiltInShapes.All[0].Id, Is.EqualTo (BuiltInShapes.DEFAULT_ID));
	}

	[Test]
	public void AllShapesFillTheirBox ([Values (200, 30)] int width, [Values (10, 120)] int height)
	{
		foreach (ShapeDefinition shape in BuiltInShapes.All) {
			AssertBounds (shape.CreatePath (width, height, 8), 0, 0, width, height, 0.1);
			Assert.That (shape.AspectRatio, Is.InRange (0.5, 2));
		}
	}

	private static ShapeDefinition Read (string content)
		=> ShapeFileReader.Read (new MemoryStream (Encoding.UTF8.GetBytes (content)), "id", "File name");

	private static string CreateFile (string geometry, string attributes = "")
	{
		return $"""
			<?xml version="1.0" encoding="utf-8"?>
			<!-- A comment -->
			<ps:SimpleGeometryShape xmlns="clr-namespace:PaintDotNet.UI.Media;assembly=PaintDotNet.Framework"
				xmlns:ps="clr-namespace:PaintDotNet.Shapes;assembly=PaintDotNet.Framework" {attributes}>
				{geometry}
			</ps:SimpleGeometryShape>
			""";
	}

	[Test]
	public void ReadShapeWithAttribute ()
	{
		ShapeDefinition shape = Read (CreateFile ("", """DisplayName="My &amp; Shape" Geometry="F1 M 0,0 L 40,0 L 40,20 Z" """));

		Assert.That (shape.Name, Is.EqualTo ("My & Shape"));
		Assert.That (shape.Category, Is.EqualTo (ShapeCategory.Custom));
		Assert.That (shape.AspectRatio, Is.EqualTo (2).Within (TOLERANCE));
		Assert.That (shape.CreatePath (10, 10, 0).FillRule, Is.EqualTo (FillRule.Winding));
	}

	[Test]
	public void ReadShapeWithoutName ()
	{
		Assert.That (Read (CreateFile ("", """Geometry="M 0,0 L 1,1" """)).Name, Is.EqualTo ("File name"));
	}

	[TestCase ("""<RectangleGeometry Rect="5,5,40,20" RadiusX="3" RadiusY="4"/>""", 2)]
	[TestCase ("""<EllipseGeometry Center="5,5" RadiusX="20" RadiusY="5"/>""", 4)]
	[TestCase ("""<PathGeometry Figures="M 0,0 L 30,0 0,10 Z"/>""", 3)]
	[TestCase ("""<PathGeometry Figures="M 0,0 L 30,0 0,10 Z" Transform="0,1,1,0,5,5"/>""", 1.0 / 3)]
	[TestCase ("""<ps:SimpleGeometryShape.Geometry><LineGeometry StartPoint="0,0" EndPoint="20,10"/></ps:SimpleGeometryShape.Geometry>""", 2)]
	[TestCase (
		"""
		<GeometryGroup FillRule="Nonzero">
			<EllipseGeometry Center="10,10" RadiusX="10" RadiusY="10"/>
			<RectangleGeometry Rect="30,5,10,10"/>
		</GeometryGroup>
		""", 2)]
	[TestCase (
		"""
		<PathGeometry FillRule="Nonzero">
			<PathGeometry.Figures>
				<PathFigureCollection>
					<PathFigure StartPoint="0,0" IsClosed="True">
						<PathFigure.Segments>
							<LineSegment Point="50,0"/>
							<PolyLineSegment Points="50,5 50,10"/>
							<BezierSegment Point1="40,10" Point2="35,10" Point3="30,10"/>
							<QuadraticBezierSegment Point1="25,10" Point2="20,10"/>
							<ArcSegment Size="20,10" Point="0,0" SweepDirection="Clockwise"/>
						</PathFigure.Segments>
					</PathFigure>
				</PathFigureCollection>
			</PathGeometry.Figures>
		</PathGeometry>
		""", 5)]
	public void ReadGeometry (string geometry, double aspectRatio)
	{
		Assert.That (Read (CreateFile (geometry)).AspectRatio, Is.EqualTo (aspectRatio).Within (0.01));
	}

	[Test]
	public void FiguresWithoutAreaAreNotFilled ()
	{
		ShapeDefinition shape = Read (CreateFile (
			"""
			<PathGeometry>
				<PathFigure StartPoint="0,0" IsFilled="False"><LineSegment Point="9,9"/></PathFigure>
				<PathFigure StartPoint="0,0"><LineSegment Point="9,0"/><LineSegment Point="9,9"/></PathFigure>
			</PathGeometry>
			"""));

		Assert.That (shape.CreatePath (9, 9, 0).Figures.Select (f => f.IsFilled), Is.EqualTo (new[] { false, true }));
	}

	[TestCase ("not xml")]
	[TestCase ("<Shape Geometry=\"M 0,0 L 1,1\"/>")]
	[TestCase ("<SimpleGeometryShape DisplayName=\"Empty\"/>")]
	[TestCase ("<SimpleGeometryShape Geometry=\"M 0,0\"/>")]
	[TestCase ("<SimpleGeometryShape Geometry=\"Hello\"/>")]
	[TestCase ("<SimpleGeometryShape><CombinedGeometry/></SimpleGeometryShape>")]
	[TestCase ("<SimpleGeometryShape><RectangleGeometry Rect=\"1,2,3\"/></SimpleGeometryShape>")]
	[TestCase ("<SimpleGeometryShape><PathGeometry><PathFigure IsClosed=\"maybe\"/></PathGeometry></SimpleGeometryShape>")]
	[TestCase ("<!DOCTYPE a [<!ENTITY b \"c\">]><SimpleGeometryShape Geometry=\"M 0,0 L 1,1\"/>")]
	public void RejectInvalidFile (string content)
	{
		Assert.Throws<FormatException> (() => Read (content));
	}

	[Test]
	public void ImportCustomShapes ()
	{
		string directory = System.IO.Path.Combine (System.IO.Path.GetTempPath (), "peters-paint-shapes-" + Guid.NewGuid ());

		try {
			ShapeCatalog catalog = new (directory);
			Assert.That (catalog.Shapes, Has.Length.EqualTo (29));

			static MemoryStream GetStream (string content) => new (Encoding.UTF8.GetBytes (content));

			ShapeDefinition shape = catalog.Import (GetStream (CreateFile ("", """DisplayName="B" Geometry="M 0,0 L 1,1" """)), "First.xaml");
			catalog.Import (GetStream (CreateFile ("", """DisplayName="A" Geometry="M 0,0 L 1,1" """)), "Second.XAML");

			Assert.Throws<FormatException> (() => catalog.Import (GetStream ("invalid"), "Third.xaml"));
			File.WriteAllText (System.IO.Path.Combine (directory, "Broken.xaml"), "invalid");

			ShapeCatalog reopened = new (directory);

			Assert.That (reopened.Shapes.Skip (29).Select (s => s.Name), Is.EqualTo (new[] { "A", "B" }));
			Assert.That (reopened.Find (shape.Id).Name, Is.EqualTo ("B"));
			Assert.That (reopened.Find ("custom/Missing").Id, Is.EqualTo (BuiltInShapes.DEFAULT_ID));
		} finally {
			Directory.Delete (directory, recursive: true);
		}
	}
}
