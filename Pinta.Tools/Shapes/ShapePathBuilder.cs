using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Cairo;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// Creates a <see cref="ShapePath"/> step by step.
/// </summary>
public sealed class ShapePathBuilder
{
	/// <summary>
	/// The distance of the control points from the ends of a curve that is close to a quarter of a circle.
	/// </summary>
	private const double QUARTER_CIRCLE = 0.5522847498;

	private readonly ImmutableArray<ShapeFigure>.Builder figures = ImmutableArray.CreateBuilder<ShapeFigure> ();
	private readonly ImmutableArray<ShapeSegment>.Builder segments = ImmutableArray.CreateBuilder<ShapeSegment> ();

	private PointD start;
	private bool is_filled = true;

	/// <summary>
	/// The end of the last segment.
	/// </summary>
	public PointD CurrentPoint { get; private set; }

	public ShapePath Build (FillRule fillRule = FillRule.Winding)
	{
		FinishFigure (isClosed: false);
		return new (figures.ToImmutable (), fillRule);
	}

	public ShapePathBuilder MoveTo (PointD point, bool isFilled = true)
	{
		FinishFigure (isClosed: false);
		start = point;
		CurrentPoint = point;
		is_filled = isFilled;
		return this;
	}

	public ShapePathBuilder LineTo (PointD point)
	{
		segments.Add (ShapeSegment.Line (point));
		CurrentPoint = point;
		return this;
	}

	public ShapePathBuilder CurveTo (PointD control1, PointD control2, PointD end)
	{
		segments.Add (ShapeSegment.Curve (control1, control2, end));
		CurrentPoint = end;
		return this;
	}

	public ShapePathBuilder QuadraticCurveTo (PointD control, PointD end)
	{
		return CurveTo (
			CurrentPoint + (control - CurrentPoint).Scaled (2.0 / 3),
			end + (control - end).Scaled (2.0 / 3),
			end);
	}

	/// <summary>
	/// Adds a part of an ellipse. The parameters have the same meaning as in SVG and XAML files
	/// (see https://www.w3.org/TR/SVG11/implnote.html#ArcImplementationNotes).
	/// </summary>
	/// <param name="rotation">The angle in degrees by which the ellipse is rotated.</param>
	public ShapePathBuilder ArcTo (double radiusX, double radiusY, double rotation, bool isLargeArc, bool isClockwise, PointD end)
	{
		PointD begin = CurrentPoint;

		radiusX = Math.Abs (radiusX);
		radiusY = Math.Abs (radiusY);

		if (begin == end)
			return this;

		if (radiusX == 0 || radiusY == 0)
			return LineTo (end);

		(double sin, double cos) = Math.SinCos (rotation * Math.PI / 180);

		// Use a coordinate system in which the axes of the ellipse are not rotated, and the center
		// between the two points is the origin.
		PointD half = (begin - end).Scaled (0.5);
		double x = cos * half.X + sin * half.Y;
		double y = -sin * half.X + cos * half.Y;

		// Enlarge the ellipse if it is too small to reach both points.
		double size = x * x / (radiusX * radiusX) + y * y / (radiusY * radiusY);

		if (size > 1) {
			radiusX *= Math.Sqrt (size);
			radiusY *= Math.Sqrt (size);
		}

		double divisor = radiusX * radiusX * y * y + radiusY * radiusY * x * x;
		double factor = Math.Sqrt (Math.Max (0, (radiusX * radiusX * radiusY * radiusY - divisor) / divisor));

		if (isLargeArc == isClockwise)
			factor = -factor;

		double centerX = factor * radiusX * y / radiusY;
		double centerY = -factor * radiusY * x / radiusX;

		double startAngle = Math.Atan2 ((y - centerY) / radiusY, (x - centerX) / radiusX);
		double endAngle = Math.Atan2 ((-y - centerY) / radiusY, (-x - centerX) / radiusX);
		double sweep = endAngle - startAngle;

		if (isClockwise && sweep < 0)
			sweep += 2 * Math.PI;
		else if (!isClockwise && sweep > 0)
			sweep -= 2 * Math.PI;

		PointD middle = (begin + end).Scaled (0.5);

		PointD ToOutside (double px, double py)
		{
			double ex = centerX + radiusX * px;
			double ey = centerY + radiusY * py;
			return new (middle.X + cos * ex - sin * ey, middle.Y + sin * ex + cos * ey);
		}

		int count = Math.Max (1, (int) Math.Ceiling (Math.Abs (sweep) / (Math.PI / 2) - 1e-9));
		double step = sweep / count;
		double distance = 4.0 / 3 * Math.Tan (step / 4);

		for (int i = 0; i < count; i++) {

			(double sin1, double cos1) = Math.SinCos (startAngle + i * step);
			(double sin2, double cos2) = Math.SinCos (startAngle + (i + 1) * step);

			CurveTo (
				ToOutside (cos1 - distance * sin1, sin1 + distance * cos1),
				ToOutside (cos2 + distance * sin2, sin2 - distance * cos2),
				i == count - 1 ? end : ToOutside (cos2, sin2));
		}

		return this;
	}

	/// <summary>
	/// Connects the last point with the first point of the figure.
	/// </summary>
	public ShapePathBuilder Close ()
	{
		PointD first = start;
		FinishFigure (isClosed: true);
		CurrentPoint = first;
		return this;
	}

	public ShapePathBuilder AddPolygon (IEnumerable<PointD> points)
	{
		bool isFirst = true;

		foreach (PointD point in points) {

			if (isFirst)
				MoveTo (point);
			else
				LineTo (point);

			isFirst = false;
		}

		return Close ();
	}

	public ShapePathBuilder AddEllipse (PointD center, double radiusX, double radiusY)
		=> AddRectangle (new RectangleD (center.X - radiusX, center.Y - radiusY, 2 * radiusX, 2 * radiusY), radiusX, radiusY);

	/// <param name="radiusX">The horizontal radius of the rounded corners.</param>
	/// <param name="radiusY">The vertical radius of the rounded corners.</param>
	public ShapePathBuilder AddRectangle (RectangleD r, double radiusX = 0, double radiusY = 0)
	{
		double right = r.X + r.Width;
		double bottom = r.Y + r.Height;

		radiusX = Math.Clamp (radiusX, 0, r.Width / 2);
		radiusY = Math.Clamp (radiusY, 0, r.Height / 2);

		if (radiusX == 0 || radiusY == 0)
			return AddPolygon ([new (r.X, r.Y), new (right, r.Y), new (right, bottom), new (r.X, bottom)]);

		double cx = radiusX * (1 - QUARTER_CIRCLE);
		double cy = radiusY * (1 - QUARTER_CIRCLE);

		MoveTo (new (r.X + radiusX, r.Y));

		LineToIfDifferent (new (right - radiusX, r.Y));
		CurveTo (new (right - cx, r.Y), new (right, r.Y + cy), new (right, r.Y + radiusY));
		LineToIfDifferent (new (right, bottom - radiusY));
		CurveTo (new (right, bottom - cy), new (right - cx, bottom), new (right - radiusX, bottom));
		LineToIfDifferent (new (r.X + radiusX, bottom));
		CurveTo (new (r.X + cx, bottom), new (r.X, bottom - cy), new (r.X, bottom - radiusY));
		LineToIfDifferent (new (r.X, r.Y + radiusY));
		CurveTo (new (r.X, r.Y + cy), new (r.X + cx, r.Y), new (r.X + radiusX, r.Y));

		return Close ();
	}

	/// <summary>
	/// Adds the figures of another path.
	/// </summary>
	public ShapePathBuilder AddPath (ShapePath path)
	{
		FinishFigure (isClosed: false);
		figures.AddRange (path.Figures);
		return this;
	}

	private void LineToIfDifferent (PointD point)
	{
		if (Math.Abs (point.X - CurrentPoint.X) > 1e-9 || Math.Abs (point.Y - CurrentPoint.Y) > 1e-9)
			LineTo (point);
	}

	private void FinishFigure (bool isClosed)
	{
		if (segments.Count > 0)
			figures.Add (new (start, segments.ToImmutable (), isClosed, is_filled));

		segments.Clear ();

		// If the next segment isn't preceded by a new start point, it continues at the start of this figure.
		if (isClosed)
			CurrentPoint = start;
	}
}
