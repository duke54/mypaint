using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Cairo;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// A part of the outline of a shape: a straight line, or a cubic Bézier curve.
/// </summary>
public readonly record struct ShapeSegment (PointD Control1, PointD Control2, PointD End, bool IsCurve)
{
	public static ShapeSegment Line (PointD end) => new (end, end, end, false);
	public static ShapeSegment Curve (PointD control1, PointD control2, PointD end) => new (control1, control2, end, true);
}

/// <summary>
/// A connected line of segments.
/// </summary>
/// <param name="IsFilled">Whether the area within the line belongs to the shape.</param>
public sealed record ShapeFigure (PointD Start, ImmutableArray<ShapeSegment> Segments, bool IsClosed, bool IsFilled);

/// <summary>
/// The outline of a shape, independent of the place and the size with which it is drawn.
/// </summary>
public sealed class ShapePath
{
	private readonly Lazy<RectangleD> bounds;

	public ShapePath (ImmutableArray<ShapeFigure> figures, FillRule fillRule)
	{
		Figures = figures;
		FillRule = fillRule;
		bounds = new (CalculateBounds);
	}

	public ImmutableArray<ShapeFigure> Figures { get; }

	public FillRule FillRule { get; }

	/// <summary>
	/// The smallest rectangle that contains the outline.
	/// </summary>
	public RectangleD Bounds => bounds.Value;

	/// <summary>
	/// Changes the coordinates of all points. The function has to map straight lines to straight lines.
	/// </summary>
	public ShapePath Transform (Func<PointD, PointD> function)
	{
		return new (
			[.. Figures.Select (figure => figure with {
				Start = function (figure.Start),
				Segments = [.. figure.Segments.Select (s => new ShapeSegment (function (s.Control1), function (s.Control2), function (s.End), s.IsCurve))],
			})],
			FillRule);
	}

	/// <summary>
	/// Moves and stretches the outline, so that its bounds are equal to the given rectangle.
	/// </summary>
	public ShapePath FitTo (RectangleD target)
	{
		RectangleD source = Bounds;

		double scaleX = source.Width > 0 ? target.Width / source.Width : 1;
		double scaleY = source.Height > 0 ? target.Height / source.Height : 1;

		return Transform (p => new (
			target.X + (p.X - source.X) * scaleX,
			target.Y + (p.Y - source.Y) * scaleY));
	}

	/// <summary>
	/// Adds the outline to the current path of a context.
	/// </summary>
	/// <param name="filledPartsOnly">Whether to leave out the figures that only consist of a line.</param>
	public void AppendTo (Context g, bool filledPartsOnly = false)
	{
		foreach (ShapeFigure figure in Figures) {

			if (filledPartsOnly && !figure.IsFilled)
				continue;

			g.MoveTo (figure.Start.X, figure.Start.Y);

			foreach (ShapeSegment s in figure.Segments) {
				if (s.IsCurve)
					g.CurveTo (s.Control1.X, s.Control1.Y, s.Control2.X, s.Control2.Y, s.End.X, s.End.Y);
				else
					g.LineTo (s.End.X, s.End.Y);
			}

			if (figure.IsClosed)
				g.ClosePath ();
		}
	}

	private RectangleD CalculateBounds ()
	{
		double left = double.PositiveInfinity;
		double top = double.PositiveInfinity;
		double right = double.NegativeInfinity;
		double bottom = double.NegativeInfinity;

		foreach (PointD p in Figures.SelectMany (GetExtremePoints)) {
			left = Math.Min (left, p.X);
			top = Math.Min (top, p.Y);
			right = Math.Max (right, p.X);
			bottom = Math.Max (bottom, p.Y);
		}

		return left > right ? RectangleD.Zero : new (left, top, right - left, bottom - top);
	}

	private static IEnumerable<PointD> GetExtremePoints (ShapeFigure figure)
	{
		yield return figure.Start;

		PointD start = figure.Start;

		foreach (ShapeSegment s in figure.Segments) {

			yield return s.End;

			if (s.IsCurve) {

				IEnumerable<double> positions =
					GetExtremePositions (start.X, s.Control1.X, s.Control2.X, s.End.X)
					.Concat (GetExtremePositions (start.Y, s.Control1.Y, s.Control2.Y, s.End.Y));

				foreach (double t in positions)
					yield return new (
						Interpolate (start.X, s.Control1.X, s.Control2.X, s.End.X, t),
						Interpolate (start.Y, s.Control1.Y, s.Control2.Y, s.End.Y, t));
			}

			start = s.End;
		}
	}

	private static double Interpolate (double p0, double p1, double p2, double p3, double t)
	{
		double u = 1 - t;
		return u * u * u * p0 + 3 * u * u * t * p1 + 3 * u * t * t * p2 + t * t * t * p3;
	}

	/// <summary>
	/// Finds the positions between 0 and 1 where the derivative of a Bézier curve is zero.
	/// </summary>
	private static IEnumerable<double> GetExtremePositions (double p0, double p1, double p2, double p3)
	{
		double a = -p0 + 3 * p1 - 3 * p2 + p3;
		double b = 2 * (p0 - 2 * p1 + p2);
		double c = p1 - p0;

		if (Math.Abs (a) < 1e-12) {
			if (Math.Abs (b) > 1e-12 && -c / b is > 0 and < 1)
				yield return -c / b;
			yield break;
		}

		double discriminant = b * b - 4 * a * c;

		if (discriminant < 0)
			yield break;

		double root = Math.Sqrt (discriminant);

		if ((-b + root) / (2 * a) is double t1 and > 0 and < 1)
			yield return t1;

		if ((-b - root) / (2 * a) is double t2 and > 0 and < 1)
			yield return t2;
	}
}
