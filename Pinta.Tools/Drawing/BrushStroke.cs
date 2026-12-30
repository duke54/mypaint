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

	private readonly ImageSurface coverage;
	private readonly BrushTip tip;
	private readonly double tip_distance;
	private readonly bool is_continuous;

	private PointD? last_position;
	private double distance_to_next_tip;

	/// <param name="coverage">The surface to which the tips are added. It only has an alpha channel.</param>
	/// <param name="spacing">The distance between the tips, as a part of their diameter.</param>
	public BrushStroke (ImageSurface coverage, BrushTip tip, double spacing)
	{
		this.coverage = coverage;
		this.tip = tip;
		tip_distance = tip.Diameter * spacing;
		is_continuous = spacing <= CONTINUOUS_SPACING;
	}

	/// <summary>
	/// Continues the stroke in a straight line.
	/// </summary>
	/// <returns>The area that can have changed. It is empty if no tip was added.</returns>
	public RectangleI MoveTo (PointD position)
	{
		if (last_position is not PointD start) {
			last_position = position;
			distance_to_next_tip = tip_distance;
			return tip.Stamp (coverage, position);
		}

		if (is_continuous) {
			last_position = position;
			return tip.Draw (coverage, start, position);
		}

		RectangleI changed = RectangleI.Zero;
		double length = start.Distance (position);
		double distance = distance_to_next_tip;

		for (; distance <= length; distance += tip_distance) {
			RectangleI tipArea = tip.Stamp (coverage, Utility.Lerp (start, position, (float) (distance / length)));
			changed = changed.IsEmpty ? tipArea : tipArea.IsEmpty ? changed : changed.Union (tipArea);
		}

		last_position = position;
		distance_to_next_tip = distance - length;

		return changed;
	}
}
