using System;

namespace Pinta.Core;

/// <summary>
/// Converts between the zoom level and the position of the zoom slider. The slider is logarithmic,
/// and the original size is in the center.
/// </summary>
public static class ZoomSliderScale
{
	public const double MINIMUM_ZOOM = 0.01;
	public const double MAXIMUM_ZOOM = 36;

	/// <returns>-1 to 1, with 0 for the original size</returns>
	public static double ToPosition (double zoom)
	{
		double clamped = Math.Clamp (zoom, MINIMUM_ZOOM, MAXIMUM_ZOOM);

		return clamped < 1
			? -Math.Log (clamped) / Math.Log (MINIMUM_ZOOM)
			: Math.Log (clamped) / Math.Log (MAXIMUM_ZOOM);
	}

	/// <param name="position">-1 to 1, with 0 for the original size</param>
	public static double ToZoom (double position)
	{
		double clamped = Math.Clamp (position, -1, 1);

		return clamped < 0
			? Math.Pow (MINIMUM_ZOOM, -clamped)
			: Math.Pow (MAXIMUM_ZOOM, clamped);
	}
}
