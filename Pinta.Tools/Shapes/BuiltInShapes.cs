using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Cairo;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// The shapes that belong to the application.
/// </summary>
public static class BuiltInShapes
{
	public const string DEFAULT_ID = "rectangle";

	private static readonly Lazy<ImmutableArray<ShapeDefinition>> all = new (Create);

	public static ImmutableArray<ShapeDefinition> All => all.Value;

	private static ImmutableArray<ShapeDefinition> Create () => [

		// --- Basic

		new ("rectangle", Translations.GetString ("Rectangle"), ShapeCategory.Basic,
			ShapePathParser.Parse ("M 0,0 H 100 V 100 H 0 Z")),
		new ("rounded-rectangle", Translations.GetString ("Rounded Rectangle"), ShapeCategory.Basic, 1,
			(width, height, corner) => new ShapePathBuilder ().AddRectangle (new (0, 0, width, height), corner, corner).Build ()),
		new ("ellipse", Translations.GetString ("Ellipse"), ShapeCategory.Basic,
			new ShapePathBuilder ().AddEllipse (new (0, 0), 50, 50).Build ()),
		new ("diamond", Translations.GetString ("Diamond"), ShapeCategory.Basic,
			ShapePathParser.Parse ("M 50,0 L 100,50 50,100 0,50 Z")),
		new ("trapezoid", Translations.GetString ("Trapezoid"), ShapeCategory.Basic,
			ShapePathParser.Parse ("M 25,0 H 75 L 100,70 H 0 Z")),
		new ("parallelogram", Translations.GetString ("Parallelogram"), ShapeCategory.Basic,
			ShapePathParser.Parse ("M 28,0 H 110 L 82,70 H 0 Z")),
		new ("triangle", Translations.GetString ("Triangle"), ShapeCategory.Basic,
			CreateRegularPolygon (3)),
		new ("right-triangle", Translations.GetString ("Right Triangle"), ShapeCategory.Basic,
			ShapePathParser.Parse ("M 0,0 L 100,100 H 0 Z")),

		// --- Polygons and stars

		new ("pentagon", Translations.GetString ("Pentagon"), ShapeCategory.PolygonsAndStars,
			CreateRegularPolygon (5)),
		new ("hexagon", Translations.GetString ("Hexagon"), ShapeCategory.PolygonsAndStars,
			CreateRegularPolygon (6)),
		new ("heptagon", Translations.GetString ("Heptagon"), ShapeCategory.PolygonsAndStars,
			CreateRegularPolygon (7)),
		new ("octagon", Translations.GetString ("Octagon"), ShapeCategory.PolygonsAndStars,
			CreateRegularPolygon (8)),
		new ("three-point-star", Translations.GetString ("Three-Point Star"), ShapeCategory.PolygonsAndStars,
			CreateStar (3, 0.22)),
		new ("four-point-star", Translations.GetString ("Four-Point Star"), ShapeCategory.PolygonsAndStars,
			CreateStar (4, 0.35)),
		new ("five-point-star", Translations.GetString ("Five-Point Star"), ShapeCategory.PolygonsAndStars,
			CreateStar (5, 0.381966)), // The edges of opposite points are on the same line.
		new ("six-point-star", Translations.GetString ("Six-Point Star"), ShapeCategory.PolygonsAndStars,
			CreateStar (6, 0.57735)), // Consists of two triangles.

		// --- Arrows

		new ("arrow", Translations.GetString ("Arrow"), ShapeCategory.Arrows,
			ShapePathParser.Parse ("M 0,26 H 58 V 0 L 110,50 58,100 V 74 H 0 Z")),
		new ("notched-arrow", Translations.GetString ("Notched Arrow"), ShapeCategory.Arrows,
			ShapePathParser.Parse ("M 0,26 H 58 V 0 L 110,50 58,100 V 74 H 0 L 24,50 Z")),
		new ("pentagon-arrow", Translations.GetString ("Pentagon Arrow"), ShapeCategory.Arrows,
			ShapePathParser.Parse ("M 0,0 H 70 L 110,40 70,80 H 0 Z")),
		new ("chevron-arrow", Translations.GetString ("Chevron Arrow"), ShapeCategory.Arrows,
			ShapePathParser.Parse ("M 0,0 H 60 L 100,45 60,90 H 0 L 40,45 Z")),

		// --- Callouts

		new ("rectangular-callout", Translations.GetString ("Rectangular Callout"), ShapeCategory.Callouts,
			ShapePathParser.Parse ("M 0,0 H 120 V 72 H 52 L 24,100 V 72 H 0 Z")),
		new ("rounded-rectangular-callout", Translations.GetString ("Rounded Rectangular Callout"), ShapeCategory.Callouts, 1.2,
			CreateRoundedCallout),
		new ("elliptical-callout", Translations.GetString ("Elliptical Callout"), ShapeCategory.Callouts,
			CreateEllipticalCallout ()),
		new ("cloud-callout", Translations.GetString ("Cloud Callout"), ShapeCategory.Callouts,
			CreateCloudCallout ()),

		// --- Symbols

		new ("check-mark", Translations.GetString ("Check Mark"), ShapeCategory.Symbols,
			ShapePathParser.Parse ("M 0,54 L 15,39 38,62 86,0 104,14 40,96 Z")),
		new ("multiply", Translations.GetString ("Multiply"), ShapeCategory.Symbols,
			ShapePathParser.Parse ("M 18,0 L 50,32 82,0 100,18 68,50 100,82 82,100 50,68 18,100 0,82 32,50 0,18 Z")),
		new ("gear", Translations.GetString ("Gear"), ShapeCategory.Symbols,
			CreateGear (teeth: 8)),
		new ("heart", Translations.GetString ("Heart"), ShapeCategory.Symbols,
			ShapePathParser.Parse ("M 50,94 C 32,76 0,56 0,28 C 0,12 12,0 27,0 C 37,0 46,6 50,16 C 54,6 63,0 73,0 C 88,0 100,12 100,28 C 100,56 68,76 50,94 Z")),
		new ("lightning-bolt", Translations.GetString ("Lightning Bolt"), ShapeCategory.Symbols,
			ShapePathParser.Parse ("M 34,0 L 74,0 54,36 80,36 14,104 32,58 4,58 Z")),
	];

	/// <summary>
	/// Creates a polygon with equal sides. The side at the bottom is horizontal.
	/// </summary>
	private static ShapePath CreateRegularPolygon (int sides)
	{
		double first = Math.PI / 2 + Math.PI / sides;

		return new ShapePathBuilder ()
			.AddPolygon (Enumerable.Range (0, sides).Select (i => GetPointOnCircle (100, first + 2 * Math.PI * i / sides)))
			.Build ();
	}

	/// <summary>
	/// Creates a star with one point at the top.
	/// </summary>
	private static ShapePath CreateStar (int points, double innerRadius)
	{
		return new ShapePathBuilder ()
			.AddPolygon (Enumerable.Range (0, 2 * points).Select (i => GetPointOnCircle (i % 2 == 0 ? 100 : 100 * innerRadius, Math.PI * i / points - Math.PI / 2)))
			.Build ();
	}

	private static ShapePath CreateGear (int teeth)
	{
		const double OUTER_RADIUS = 100;
		const double INNER_RADIUS = 76;
		const double HOLE_RADIUS = 34;

		double angle = 2 * Math.PI / teeth;

		IEnumerable<PointD> GetTooth (int index)
		{
			double middle = index * angle - Math.PI / 2;
			yield return GetPointOnCircle (INNER_RADIUS, middle - 0.29 * angle);
			yield return GetPointOnCircle (OUTER_RADIUS, middle - 0.18 * angle);
			yield return GetPointOnCircle (OUTER_RADIUS, middle + 0.18 * angle);
			yield return GetPointOnCircle (INNER_RADIUS, middle + 0.29 * angle);
		}

		return new ShapePathBuilder ()
			.AddPolygon (Enumerable.Range (0, teeth).SelectMany (GetTooth))
			.AddEllipse (new (0, 0), HOLE_RADIUS, HOLE_RADIUS)
			.Build (FillRule.EvenOdd);
	}

	private static ShapePath CreateRoundedCallout (double width, double height, double corner)
	{
		double bottom = 0.72 * height;
		double tailLeft = 0.2 * width;
		double tailRight = 0.43 * width;

		// The corner at the left of the tail can't be larger than the space next to it.
		double radius = Math.Clamp (corner, 0, Math.Min (tailLeft, bottom / 2));

		return new ShapePathBuilder ()
			.MoveTo (new (radius, 0))
			.LineTo (new (width - radius, 0))
			.ArcTo (radius, radius, 0, false, true, new (width, radius))
			.LineTo (new (width, bottom - radius))
			.ArcTo (radius, radius, 0, false, true, new (width - radius, bottom))
			.LineTo (new (tailRight, bottom))
			.LineTo (new (tailLeft, height))
			.LineTo (new (tailLeft, bottom))
			.LineTo (new (radius, bottom))
			.ArcTo (radius, radius, 0, false, true, new (0, bottom - radius))
			.LineTo (new (0, radius))
			.ArcTo (radius, radius, 0, false, true, new (radius, 0))
			.Close ()
			.Build ();
	}

	private static ShapePath CreateEllipticalCallout ()
	{
		const double RADIUS_X = 60;
		const double RADIUS_Y = 40;

		static PointD GetPoint (double degrees)
		{
			PointD p = GetPointOnCircle (1, degrees * Math.PI / 180);
			return new (RADIUS_X * p.X, RADIUS_Y * p.Y);
		}

		return new ShapePathBuilder ()
			.MoveTo (GetPoint (128))
			.ArcTo (RADIUS_X, RADIUS_Y, 0, true, true, GetPoint (98))
			.LineTo (new (-38, 62))
			.Close ()
			.Build ();
	}

	private static ShapePath CreateCloudCallout ()
	{
		const int BUMPS = 9;

		static PointD GetPoint (int index)
		{
			PointD p = GetPointOnCircle (1, 2 * Math.PI * index / BUMPS - 0.3);
			return new (52 * p.X, 31 * p.Y);
		}

		ShapePathBuilder builder = new ();

		builder.MoveTo (GetPoint (0));

		for (int i = 0; i < BUMPS; i++) {
			PointD end = GetPoint (i + 1);
			double distance = (end - builder.CurrentPoint) is var d ? Math.Sqrt (d.X * d.X + d.Y * d.Y) : 0;
			builder.ArcTo (0.56 * distance, 0.56 * distance, 0, false, true, end);
		}

		return builder
			.Close ()
			.AddEllipse (new (-36, 45), 8, 6)
			.AddEllipse (new (-50, 58), 5, 4)
			.Build ();
	}

	private static PointD GetPointOnCircle (double radius, double angle)
		=> new (radius * Math.Cos (angle), radius * Math.Sin (angle));
}
