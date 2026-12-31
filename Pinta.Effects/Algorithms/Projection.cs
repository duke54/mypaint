using System;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Converts positions in a plane to the positions at which they are seen from another direction. Straight lines stay straight.
/// </summary>
/// <remarks>
/// The formula for the corners is from "Fundamentals of Texture Mapping and Image Warping" by P. Heckbert (1989).
/// </remarks>
internal sealed class Projection
{
	// The rows of a 3x3 matrix
	private readonly double a, b, c, d, e, f, g, h, i;

	private Projection (double a, double b, double c, double d, double e, double f, double g, double h, double i)
	{
		this.a = a;
		this.b = b;
		this.c = c;
		this.d = d;
		this.e = e;
		this.f = f;
		this.g = g;
		this.h = h;
		this.i = i;
	}

	/// <summary>
	/// Moves the corners (0, 0), (1, 0), (1, 1) and (0, 1) to the given ones.
	/// </summary>
	public static Projection FromUnitSquare (Quadrilateral corners)
	{
		PointD p0 = corners.TopLeft;
		PointD p1 = corners.TopRight;
		PointD p2 = corners.BottomRight;
		PointD p3 = corners.BottomLeft;

		double sumX = p0.X - p1.X + p2.X - p3.X;
		double sumY = p0.Y - p1.Y + p2.Y - p3.Y;

		double dx1 = p1.X - p2.X;
		double dx2 = p3.X - p2.X;
		double dy1 = p1.Y - p2.Y;
		double dy2 = p3.Y - p2.Y;
		double determinant = dx1 * dy2 - dx2 * dy1;

		// The formula can't be used if three of the corners are on one line. In this case, the image has no perspective.
		double g = determinant == 0 ? 0 : (sumX * dy2 - dx2 * sumY) / determinant;
		double h = determinant == 0 ? 0 : (dx1 * sumY - sumX * dy1) / determinant;

		return new (
			p1.X - p0.X + g * p1.X, p3.X - p0.X + h * p3.X, p0.X,
			p1.Y - p0.Y + g * p1.Y, p3.Y - p0.Y + h * p3.Y, p0.Y,
			g, h, 1);
	}

	/// <returns>Null if several positions are moved to the same one</returns>
	public Projection? Invert ()
	{
		double determinant = a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);
		if (Math.Abs (determinant) < 1e-9)
			return null;

		// The factor of the matrix has no influence on the result, but its sign shows which positions are visible.
		double scale = 1 / determinant;
		return new (
			(e * i - f * h) * scale, (c * h - b * i) * scale, (b * f - c * e) * scale,
			(f * g - d * i) * scale, (a * i - c * g) * scale, (c * d - a * f) * scale,
			(d * h - e * g) * scale, (b * g - a * h) * scale, (a * e - b * d) * scale);
	}

	/// <returns>Null for positions behind the horizon</returns>
	public PointD? Transform (PointD position)
	{
		double depth = g * position.X + h * position.Y + i;
		if (depth <= 1e-9)
			return null;

		return new (
			(a * position.X + b * position.Y + c) / depth,
			(d * position.X + e * position.Y + f) / depth);
	}
}
