using System;
using System.Collections.Generic;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// Divides the path of the mouse pointer into steps with the same length.
/// </summary>
internal sealed class DabPath (PointD start, double distance)
{
	private PointD last = start;

	/// <summary>
	/// Returns the points up to the new position of the mouse pointer. The remaining distance is used by the next call.
	/// </summary>
	public IEnumerable<PointD> MoveTo (PointD position)
	{
		double length = last.Distance (position);

		for (; length >= distance; length -= distance) {
			last += (position - last).Scaled (distance / length);
			yield return last;
		}
	}
}
