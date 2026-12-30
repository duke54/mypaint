using System;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// The place, the size, and the rotation of a shape on the canvas.
/// </summary>
/// <param name="Width">The width before the rotation. A negative width mirrors the shape horizontally.</param>
/// <param name="Height">The height before the rotation. A negative height mirrors the shape vertically.</param>
/// <param name="Angle">The clockwise rotation around the center in radians.</param>
public readonly record struct ShapeBox (PointD Center, double Width, double Height, double Angle)
{
	/// <summary>
	/// Creates a box between two opposite corners. The box is never mirrored.
	/// </summary>
	/// <param name="aspectRatio">The required relation of the width to the height, or null.</param>
	/// <param name="isCentered">Whether the first point is the center instead of a corner.</param>
	public static ShapeBox FromPoints (PointD first, PointD second, double? aspectRatio = null, bool isCentered = false)
	{
		ShapeBox start = new (first, 0, 0, 0);
		ShapeBox result = start.Resize (1, 1, second, aspectRatio, isCentered);
		return result with { Width = Math.Abs (result.Width), Height = Math.Abs (result.Height) };
	}

	/// <param name="local">A position relative to the center, before the rotation.</param>
	public PointD ToCanvas (PointD local)
	{
		(double sin, double cos) = Math.SinCos (Angle);
		return new (
			Center.X + cos * local.X - sin * local.Y,
			Center.Y + sin * local.X + cos * local.Y);
	}

	/// <returns>The position relative to the center, before the rotation.</returns>
	public PointD ToLocal (PointD canvas)
	{
		(double sin, double cos) = Math.SinCos (Angle);
		PointD p = canvas - Center;
		return new (
			cos * p.X + sin * p.Y,
			-sin * p.X + cos * p.Y);
	}

	public bool Contains (PointD canvas)
	{
		PointD p = ToLocal (canvas);
		return Math.Abs (p.X) <= Math.Abs (Width) / 2 && Math.Abs (p.Y) <= Math.Abs (Height) / 2;
	}

	/// <summary>
	/// Gets the position of a corner or of the middle of a side.
	/// </summary>
	/// <param name="horizontal">-1 for the left side, 0 for the middle, and 1 for the right side.</param>
	/// <param name="vertical">-1 for the top, 0 for the middle, and 1 for the bottom.</param>
	public PointD GetHandlePosition (int horizontal, int vertical)
		=> ToCanvas (new (horizontal * Width / 2, vertical * Height / 2));

	/// <summary>
	/// Moves a corner or a side to the given position, while the opposite corner or side stays in its place.
	/// </summary>
	/// <param name="horizontal">See <see cref="GetHandlePosition"/>.</param>
	/// <param name="vertical">See <see cref="GetHandlePosition"/>.</param>
	/// <param name="aspectRatio">The required relation of the width to the height, or null.</param>
	/// <param name="isCentered">Whether the center stays in its place instead of the opposite side.</param>
	public ShapeBox Resize (int horizontal, int vertical, PointD position, double? aspectRatio, bool isCentered)
	{
		PointD p = ToLocal (position);

		PointD fixedPoint =
			isCentered
			? PointD.Zero
			: new (-horizontal * Width / 2, -vertical * Height / 2);

		double factor = isCentered ? 2 : 1;
		double width = horizontal == 0 ? Width : factor * horizontal * (p.X - fixedPoint.X);
		double height = vertical == 0 ? Height : factor * vertical * (p.Y - fixedPoint.Y);

		if (aspectRatio is double ratio && ratio > 0) {

			// The larger side determines the size of the box, so that the box reaches the position.
			bool useWidth = vertical == 0 || (horizontal != 0 && Math.Abs (width) >= Math.Abs (height) * ratio);

			if (useWidth)
				height = Math.CopySign (Math.Abs (width) / ratio, height);
			else
				width = Math.CopySign (Math.Abs (height) * ratio, width);
		}

		PointD center =
			isCentered
			? Center
			: ToCanvas (new (fixedPoint.X + horizontal * width / 2, fixedPoint.Y + vertical * height / 2));

		return this with { Center = center, Width = width, Height = height };
	}
}
