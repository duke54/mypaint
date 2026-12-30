using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// Places brush tips at regular distances along the path of the mouse pointer.
/// If the distances are small, the tips form a continuous line.
/// </summary>
internal sealed class BrushStroke
{
	/// <summary>
	/// The largest spacing that results in a continuous line. The shape of the
	/// single tips becomes visible if the distance between them is larger.
	/// </summary>
	private const double CONTINUOUS_SPACING = 0.25;

	/// <summary>
	/// The diameter of the tip changes in steps of this number of pixels, which are not visible.
	/// </summary>
	private const double DIAMETER_STEP = 0.5;

	/// <summary>
	/// The smallest distance between tips. It limits the time for drawing with a very low pressure.
	/// </summary>
	private const double MINIMUM_TIP_DISTANCE = 0.25;

	private readonly ImageSurface coverage;
	private readonly BrushTip tip;
	private readonly double spacing;
	private readonly bool is_continuous;

	/// <param name="coverage">The surface to which the tips are added. It only has an alpha channel.</param>
	/// <param name="spacing">The distance between the tips, as a part of their diameter.</param>
	public BrushStroke (ImageSurface coverage, BrushTip tip, double spacing)
	{
		this.coverage = coverage;
		this.tip = tip;
		this.spacing = spacing;
		is_continuous = spacing <= CONTINUOUS_SPACING;
	}

	/// <summary>
	/// Describes how a stroke is continued.
	/// </summary>
	/// <param name="LastPoint">The end of the stroke, or null if it was not started.</param>
	/// <param name="DistanceToNextTip">The distance from the end of the stroke to the next tip.</param>
	public readonly record struct Progress (StrokePoint? LastPoint, double DistanceToNextTip);

	/// <summary>
	/// If the coverage is restored, this has to be restored as well.
	/// </summary>
	public Progress CurrentProgress { get; set; }

	/// <summary>
	/// The largest distance between the path of the stroke and a pixel that belongs to it.
	/// </summary>
	public double Margin => tip.Diameter / 2 + 1;

	/// <summary>
	/// Continues the stroke in a straight line.
	/// </summary>
	/// <returns>The area that can have changed. It is empty if no tip was added.</returns>
	public RectangleI MoveTo (StrokePoint end)
	{
		if (CurrentProgress.LastPoint is not StrokePoint start) {
			CurrentProgress = new (end, GetTipDistance (end.Size));
			return GetTip (end.Size).Stamp (coverage, end.Position);
		}

		return is_continuous ? DrawLine (start, end) : AddTips (start, end);
	}

	private BrushTip GetTip (double size)
		=> tip with { Diameter = tip.Diameter * size };

	private double GetTipDistance (double size)
		=> Math.Max (MINIMUM_TIP_DISTANCE, tip.Diameter * size * spacing);

	private RectangleI DrawLine (StrokePoint start, StrokePoint end)
	{
		CurrentProgress = new (end, 0);

		if (start.Size == end.Size)
			return GetTip (end.Size).Draw (coverage, start.Position, end.Position);

		RectangleI changed = RectangleI.Zero;
		int steps = (int) Math.Ceiling (Math.Abs (end.Size - start.Size) * tip.Diameter / DIAMETER_STEP);
		StrokePoint current = start;

		for (int i = 1; i <= steps; i++) {
			StrokePoint next = StrokePoint.Lerp (start, end, (double) i / steps);
			changed = Union (changed, GetTip (next.Size).Draw (coverage, current.Position, next.Position));
			current = next;
		}

		return changed;
	}

	private RectangleI AddTips (StrokePoint start, StrokePoint end)
	{
		RectangleI changed = RectangleI.Zero;
		double length = start.Position.Distance (end.Position);
		double distance = CurrentProgress.DistanceToNextTip;

		while (distance <= length) {
			StrokePoint point = StrokePoint.Lerp (start, end, length == 0 ? 1 : distance / length);
			changed = Union (changed, GetTip (point.Size).Stamp (coverage, point.Position));
			distance += GetTipDistance (point.Size);
		}

		CurrentProgress = new (end, distance - length);

		return changed;
	}

	public static RectangleI Union (RectangleI a, RectangleI b)
		=> a.IsEmpty ? b : b.IsEmpty ? a : a.Union (b);
}
