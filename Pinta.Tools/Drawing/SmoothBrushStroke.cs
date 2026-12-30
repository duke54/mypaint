using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Cairo;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// Draws a brush stroke with curves instead of straight lines between the positions of the mouse pointer.
///
/// The curve between two points depends on the point that follows. Nevertheless, the stroke always
/// reaches the mouse pointer: its end is drawn provisionally, and it is replaced with the next movement.
/// </summary>
internal sealed class SmoothBrushStroke
{
	private readonly ImageSurface coverage;
	private readonly BrushStroke stroke;
	private readonly double minimum_distance;

	/// <summary>
	/// The last points that determine the curve. There are three of them at most.
	/// </summary>
	private readonly List<StrokePoint> points = [];

	private Backup? backup;

	/// <summary>
	/// The content of an area before the provisional end of the stroke was drawn.
	/// </summary>
	private sealed record Backup (RectangleI Area, byte[] Coverage, BrushStroke.Progress Progress);

	/// <param name="minimumDistance">
	/// Points that are closer together don't determine the curve, because this would show each small
	/// movement of the hand.
	/// </param>
	public SmoothBrushStroke (ImageSurface coverage, BrushStroke stroke, double minimumDistance)
	{
		this.coverage = coverage;
		this.stroke = stroke;
		minimum_distance = minimumDistance;
	}

	/// <summary>
	/// Continues the stroke to the position of the mouse pointer.
	/// </summary>
	/// <returns>The area that can have changed. It is empty if no tip was added.</returns>
	public RectangleI MoveTo (StrokePoint point)
	{
		if (points.Count == 0) {
			points.Add (point);
			return stroke.MoveTo (point);
		}

		RectangleI changed = Restore ();
		StrokePoint? end = null;

		if (point.Position.Distance (points[^1].Position) >= minimum_distance) {

			if (points.Count > 1)
				changed = BrushStroke.Union (changed, Draw (CreateCurve (points.Count > 2 ? points[^3] : null, points[^2], points[^1], point)));

			points.Add (point);
			if (points.Count > 3)
				points.RemoveAt (0);

		} else if (point != points[^1]) {
			end = point;
		}

		List<StrokePoint> provisional = [];

		if (points.Count > 1)
			provisional.AddRange (CreateCurve (points.Count > 2 ? points[^3] : null, points[^2], points[^1], end));

		if (end is StrokePoint last)
			provisional.AddRange (CreateCurve (points.Count > 1 ? points[^2] : null, points[^1], last, null));

		Save (provisional);

		return BrushStroke.Union (changed, Draw (provisional));
	}

	private RectangleI Draw (IEnumerable<StrokePoint> path)
	{
		RectangleI changed = RectangleI.Zero;
		foreach (StrokePoint point in path)
			changed = BrushStroke.Union (changed, stroke.MoveTo (point));
		return changed;
	}

	private void Save (List<StrokePoint> path)
	{
		if (stroke.CurrentProgress.LastPoint is not StrokePoint start || path.Count == 0)
			return;

		double left = start.Position.X, right = start.Position.X;
		double top = start.Position.Y, bottom = start.Position.Y;

		foreach (StrokePoint point in path) {
			left = Math.Min (left, point.Position.X);
			right = Math.Max (right, point.Position.X);
			top = Math.Min (top, point.Position.Y);
			bottom = Math.Max (bottom, point.Position.Y);
		}

		int x = Math.Clamp ((int) Math.Floor (left - stroke.Margin), 0, coverage.Width);
		int y = Math.Clamp ((int) Math.Floor (top - stroke.Margin), 0, coverage.Height);
		int width = Math.Clamp ((int) Math.Ceiling (right + stroke.Margin), x, coverage.Width) - x;
		int height = Math.Clamp ((int) Math.Ceiling (bottom + stroke.Margin), y, coverage.Height) - y;

		byte[] content = new byte[width * height];

		coverage.Flush ();
		ReadOnlySpan<byte> pixels = coverage.GetData ();
		for (int row = 0; row < height; row++)
			pixels.Slice ((y + row) * coverage.Stride + x, width).CopyTo (content.AsSpan (row * width));

		backup = new (new (x, y, width, height), content, stroke.CurrentProgress);
	}

	/// <summary>
	/// Removes the provisional end of the stroke.
	/// </summary>
	private RectangleI Restore ()
	{
		if (backup is null)
			return RectangleI.Zero;

		RectangleI area = backup.Area;

		coverage.Flush ();
		Span<byte> pixels = coverage.GetData ();
		for (int row = 0; row < area.Height; row++)
			backup.Coverage.AsSpan (row * area.Width, area.Width).CopyTo (pixels.Slice ((area.Y + row) * coverage.Stride + area.X));
		coverage.MarkDirty ();

		stroke.CurrentProgress = backup.Progress;
		backup = null;

		return area;
	}

	/// <summary>
	/// Creates a centripetal Catmull-Rom spline between two points. It goes through all points without loops.
	/// </summary>
	/// <param name="before">The point before the start, or null if the stroke begins with the start.</param>
	/// <param name="after">The point after the end, or null if it is unknown.</param>
	/// <returns>The points after the start, including the end.</returns>
	internal static ImmutableArray<StrokePoint> CreateCurve (StrokePoint? before, StrokePoint start, StrokePoint end, StrokePoint? after)
	{
		// The largest visible difference between the curve and the lines that are drawn
		const double TOLERANCE = 0.1;
		const int MAXIMUM_STEPS = 32;

		PointD p1 = start.Position;
		PointD p2 = end.Position;

		if (p1 == p2)
			return [end];

		// The curve begins or ends in the direction of the line if there is no other point.
		PointD p0 = before is StrokePoint b && b.Position != p1 ? b.Position : p1 - (p2 - p1);
		PointD p3 = after is StrokePoint a && a.Position != p2 ? a.Position : p2 + (p2 - p1);

		double t1 = Math.Sqrt (p0.Distance (p1));
		double t2 = t1 + Math.Sqrt (p1.Distance (p2));
		double t3 = t2 + Math.Sqrt (p2.Distance (p3));

		double deviation = 0;
		for (int i = 1; i <= 3; i++)
			deviation = Math.Max (deviation, GetPosition (i / 4d).Distance (StrokePoint.Lerp (start, end, i / 4d).Position));

		int steps = Math.Clamp ((int) Math.Ceiling (Math.Sqrt (deviation / TOLERANCE)), 1, MAXIMUM_STEPS);

		var result = ImmutableArray.CreateBuilder<StrokePoint> (steps);

		for (int i = 1; i < steps; i++) {
			double position = (double) i / steps;
			result.Add (new (GetPosition (position), Mathematics.Lerp (start.Size, end.Size, position)));
		}

		result.Add (end);

		return result.MoveToImmutable ();

		PointD GetPosition (double position)
		{
			double t = t1 + (t2 - t1) * position;
			PointD a1 = Interpolate (p0, p1, 0, t1, t);
			PointD a2 = Interpolate (p1, p2, t1, t2, t);
			PointD a3 = Interpolate (p2, p3, t2, t3, t);
			PointD b1 = Interpolate (a1, a2, 0, t2, t);
			PointD b2 = Interpolate (a2, a3, t1, t3, t);
			return Interpolate (b1, b2, t1, t2, t);
		}

		static PointD Interpolate (PointD from, PointD to, double fromTime, double toTime, double time)
		{
			double position = (time - fromTime) / (toTime - fromTime);
			return new (
				from.X + (to.X - from.X) * position,
				from.Y + (to.Y - from.Y) * position);
		}
	}
}
