using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using Cairo;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// Reads files with custom shapes that were made for Paint.NET. These are XAML files whose root element
/// SimpleGeometryShape has the attribute DisplayName, and contains a geometry as an attribute or as an element.
/// </summary>
public static class ShapeFileReader
{
	private const string ROOT_ELEMENT = "SimpleGeometryShape";

	/// <summary>
	/// Larger files are not shapes, and would take a long time to draw.
	/// </summary>
	private const int MAXIMUM_CHARACTERS = 2_000_000;

	/// <param name="id">Identifies the shape in the settings file.</param>
	/// <exception cref="FormatException">The file does not contain a shape that can be used.</exception>
	public static ShapeDefinition Read (Stream stream, string id, string fallbackName)
	{
		XElement root = LoadRoot (stream);

		if (root.Name.LocalName != ROOT_ELEMENT)
			throw new FormatException ($"The file does not contain a shape. The first element is {root.Name.LocalName} instead of {ROOT_ELEMENT}.");

		string? name = GetText (root, "DisplayName");
		ShapePath path = ReadGeometryProperty (root, "Geometry") ?? throw new FormatException ("The file does not contain a geometry.");

		if (path.Bounds is { Width: <= 0, Height: <= 0 })
			throw new FormatException ("The shape is empty.");

		return new ShapeDefinition (
			id,
			string.IsNullOrWhiteSpace (name) ? fallbackName : name.Trim (),
			ShapeCategory.Custom,
			path);
	}

	private static XElement LoadRoot (Stream stream)
	{
		XmlReaderSettings settings = new () {
			DtdProcessing = DtdProcessing.Prohibit,
			XmlResolver = null,
			MaxCharactersInDocument = MAXIMUM_CHARACTERS,
		};

		try {
			using XmlReader reader = XmlReader.Create (stream, settings);
			return XElement.Load (reader);
		} catch (XmlException e) {
			throw new FormatException (e.Message, e);
		}
	}

	/// <summary>
	/// Reads a geometry that is either an attribute with the short text form of a path, or a child element.
	/// </summary>
	private static ShapePath? ReadGeometryProperty (XElement element, string property)
	{
		if (GetText (element, property) is string text)
			return ShapePathParser.Parse (text);

		return GetChildren (element, property).Select (ReadGeometry).FirstOrDefault ();
	}

	private static ShapePath ReadGeometry (XElement element)
	{
		ShapePath result = element.Name.LocalName switch {
			"PathGeometry" or "StreamGeometry" => ReadPathGeometry (element),
			"GeometryGroup" => ReadGeometryGroup (element),
			"RectangleGeometry" => ReadRectangleGeometry (element),
			"EllipseGeometry" => ReadEllipseGeometry (element),
			"LineGeometry" => ReadLineGeometry (element),
			_ => throw CreateUnsupportedException (element),
		};

		return GetText (element, "Transform") is string transform ? ApplyTransform (result, transform) : result;
	}

	private static ShapePath ReadPathGeometry (XElement element)
	{
		FillRule fillRule = GetFillRule (element);
		ShapePathBuilder builder = new ();

		if ((GetText (element, "Figures") ?? GetOwnText (element)) is string figures)
			return new ShapePath (ShapePathParser.Parse (figures).Figures, fillRule);

		foreach (XElement figure in GetChildren (element, "Figures"))
			ReadFigure (figure, builder);

		return builder.Build (fillRule);
	}

	private static void ReadFigure (XElement element, ShapePathBuilder builder)
	{
		if (element.Name.LocalName != "PathFigure")
			throw CreateUnsupportedException (element);

		builder.MoveTo (GetPoint (element, "StartPoint", PointD.Zero), GetSwitch (element, "IsFilled", true));

		foreach (XElement segment in GetChildren (element, "Segments"))
			ReadSegment (segment, builder);

		if (GetSwitch (element, "IsClosed", false))
			builder.Close ();
	}

	private static void ReadSegment (XElement element, ShapePathBuilder builder)
	{
		switch (element.Name.LocalName) {
			case "LineSegment":
				builder.LineTo (GetPoint (element, "Point"));
				break;

			case "PolyLineSegment":
				foreach (PointD point in GetPoints (element, "Points"))
					builder.LineTo (point);
				break;

			case "BezierSegment":
				builder.CurveTo (GetPoint (element, "Point1"), GetPoint (element, "Point2"), GetPoint (element, "Point3"));
				break;

			case "PolyBezierSegment":
				foreach (PointD[] p in GetPoints (element, "Points").Chunk (3))
					builder.CurveTo (p[0], GetItem (p, 1), GetItem (p, 2));
				break;

			case "QuadraticBezierSegment":
				builder.QuadraticCurveTo (GetPoint (element, "Point1"), GetPoint (element, "Point2"));
				break;

			case "PolyQuadraticBezierSegment":
				foreach (PointD[] p in GetPoints (element, "Points").Chunk (2))
					builder.QuadraticCurveTo (p[0], GetItem (p, 1));
				break;

			case "ArcSegment":
				PointD size = GetPoint (element, "Size");
				builder.ArcTo (
					size.X,
					size.Y,
					GetNumber (element, "RotationAngle", 0),
					GetSwitch (element, "IsLargeArc", false),
					string.Equals (GetText (element, "SweepDirection"), "Clockwise", StringComparison.OrdinalIgnoreCase),
					GetPoint (element, "Point"));
				break;

			default:
				throw CreateUnsupportedException (element);
		}
	}

	private static ShapePath ReadGeometryGroup (XElement element)
	{
		ShapePathBuilder builder = new ();

		foreach (XElement child in GetChildren (element, "Children"))
			builder.AddPath (ReadGeometry (child));

		return builder.Build (GetFillRule (element));
	}

	private static ShapePath ReadRectangleGeometry (XElement element)
	{
		double[] r = GetNumbers (element, "Rect");

		if (r.Length != 4 || r[2] < 0 || r[3] < 0)
			throw CreateValueException (element, "Rect");

		return new ShapePathBuilder ()
			.AddRectangle (new (r[0], r[1], r[2], r[3]), GetNumber (element, "RadiusX", 0), GetNumber (element, "RadiusY", 0))
			.Build ();
	}

	private static ShapePath ReadEllipseGeometry (XElement element)
	{
		return new ShapePathBuilder ()
			.AddEllipse (
				GetPoint (element, "Center", PointD.Zero),
				Math.Abs (GetNumber (element, "RadiusX", 0)),
				Math.Abs (GetNumber (element, "RadiusY", 0)))
			.Build ();
	}

	private static ShapePath ReadLineGeometry (XElement element)
	{
		return new ShapePathBuilder ()
			.MoveTo (GetPoint (element, "StartPoint", PointD.Zero), isFilled: false)
			.LineTo (GetPoint (element, "EndPoint", PointD.Zero))
			.Build ();
	}

	/// <param name="transform">The six values of a matrix.</param>
	private static ShapePath ApplyTransform (ShapePath path, string transform)
	{
		if (transform.Trim () == "Identity")
			return path;

		double[] m = ShapePathParser.ParseNumbers (transform);

		if (m.Length != 6)
			throw new FormatException ("The transform of a geometry does not have six values.");

		return path.Transform (p => new (
			p.X * m[0] + p.Y * m[2] + m[4],
			p.X * m[1] + p.Y * m[3] + m[5]));
	}

	/// <summary>
	/// Gets the child elements that belong to a property. The elements are either placed directly
	/// in the element, or in an element with the name of the property, such as "PathGeometry.Figures".
	/// </summary>
	private static IEnumerable<XElement> GetChildren (XElement element, string property)
	{
		foreach (XElement child in element.Elements ()) {

			string name = child.Name.LocalName;

			if (!name.Contains ('.')) {
				yield return child;
				continue;
			}

			if (!name.EndsWith ("." + property))
				throw CreateUnsupportedException (child);

			foreach (XElement grandchild in child.Elements ()) {
				// The collection can be written explicitly.
				if (grandchild.Name.LocalName.EndsWith ("Collection")) {
					foreach (XElement item in grandchild.Elements ())
						yield return item;
				} else {
					yield return grandchild;
				}
			}
		}
	}

	private static string? GetOwnText (XElement element)
	{
		string text = string.Concat (element.Nodes ().OfType<XText> ().Select (t => t.Value));
		return string.IsNullOrWhiteSpace (text) ? null : text;
	}

	private static string? GetText (XElement element, string attribute)
		=> element.Attribute (attribute)?.Value;

	private static FillRule GetFillRule (XElement element)
		=> string.Equals (GetText (element, "FillRule"), "Nonzero", StringComparison.OrdinalIgnoreCase) ? FillRule.Winding : FillRule.EvenOdd;

	private static bool GetSwitch (XElement element, string attribute, bool defaultValue)
	{
		if (GetText (element, attribute) is not string text)
			return defaultValue;

		return bool.TryParse (text, out bool result) ? result : throw CreateValueException (element, attribute);
	}

	private static double GetNumber (XElement element, string attribute, double defaultValue)
	{
		if (GetText (element, attribute) is null)
			return defaultValue;

		return GetNumbers (element, attribute) is [double result] ? result : throw CreateValueException (element, attribute);
	}

	private static PointD GetPoint (XElement element, string attribute, PointD? defaultValue = null)
	{
		if (defaultValue is PointD point && GetText (element, attribute) is null)
			return point;

		return GetNumbers (element, attribute) is [double x, double y] ? new (x, y) : throw CreateValueException (element, attribute);
	}

	private static IEnumerable<PointD> GetPoints (XElement element, string attribute)
	{
		double[] numbers = GetNumbers (element, attribute);

		if (numbers.Length % 2 != 0)
			throw CreateValueException (element, attribute);

		return numbers.Chunk (2).Select (p => new PointD (p[0], p[1]));
	}

	private static double[] GetNumbers (XElement element, string attribute)
		=> ShapePathParser.ParseNumbers (GetText (element, attribute) ?? throw CreateValueException (element, attribute));

	private static PointD GetItem (PointD[] points, int index)
		=> index < points.Length ? points[index] : throw new FormatException ("A curve does not have enough points.");

	private static FormatException CreateValueException (XElement element, string attribute)
		=> new ($"The attribute {attribute} of the element {element.Name.LocalName} is missing or invalid.");

	private static FormatException CreateUnsupportedException (XElement element)
		=> new ($"The element {element.Name.LocalName} is not supported.");
}
