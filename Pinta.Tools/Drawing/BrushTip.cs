using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// A round brush tip.
/// </summary>
/// <param name="Diameter">The size in pixels.</param>
/// <param name="Hardness">The part of the radius, from 0 to 1, that is fully covered. The rest becomes softer towards the edge.</param>
/// <param name="Antialiasing">If this is false, the tip only has fully covered pixels, and the hardness is ignored.</param>
internal readonly record struct BrushTip (
	double Diameter,
	double Hardness,
	bool Antialiasing)
{
	/// <summary>
	/// The size of an area for which it is useful to start several threads.
	/// </summary>
	private const int PARALLEL_THRESHOLD = 128 * 128;

	/// <summary>
	/// Adds the tip to a surface that only has an alpha channel. Areas that are covered several times
	/// keep their highest value, so that a stroke has the same hardness as its tips.
	/// </summary>
	/// <returns>The area that can have changed.</returns>
	public RectangleI Stamp (ImageSurface coverage, PointD center)
		=> Draw (coverage, center, center);

	/// <summary>
	/// Adds the shape that results from moving the tip in a straight line.
	/// </summary>
	/// <returns>The area that can have changed.</returns>
	public RectangleI Draw (ImageSurface coverage, PointD start, PointD end)
	{
		double radius = Diameter / 2;

		// The edge of the tip always covers the width of one pixel, unless it is not antialiased.
		double fadeEnd = radius + 0.5;
		double fadeStart = Math.Min (radius * Hardness, radius - 0.5);

		int left = Math.Max ((int) Math.Floor (Math.Min (start.X, end.X) - fadeEnd), 0);
		int top = Math.Max ((int) Math.Floor (Math.Min (start.Y, end.Y) - fadeEnd), 0);
		int right = Math.Min ((int) Math.Ceiling (Math.Max (start.X, end.X) + fadeEnd), coverage.Width);
		int bottom = Math.Min ((int) Math.Ceiling (Math.Max (start.Y, end.Y) + fadeEnd), coverage.Height);

		if (left >= right || top >= bottom)
			return RectangleI.Zero;

		RectangleI area = new (left, top, right - left, bottom - top);

		bool antialiasing = Antialiasing;
		bool isSoft = radius * Hardness < radius - 0.5;
		int stride = coverage.Stride;

		PointD line = end - start;
		double inverseLengthSquared = start == end ? 0 : 1 / line.MagnitudeSquared ();

		void StampRow (int y)
		{
			Span<byte> row = coverage.GetData ().Slice (y * stride + area.X, area.Width);
			double startY = y + 0.5 - start.Y;

			for (int i = 0; i < row.Length; i++) {

				// The distance between the center of the pixel and the nearest point of the line
				double startX = area.X + i + 0.5 - start.X;
				double position = Math.Clamp ((startX * line.X + startY * line.Y) * inverseLengthSquared, 0, 1);
				double dx = startX - position * line.X;
				double dy = startY - position * line.Y;
				double distanceSquared = dx * dx + dy * dy;

				if (distanceSquared >= fadeEnd * fadeEnd)
					continue;

				double value;
				if (!antialiasing) {
					value = distanceSquared <= radius * radius ? 1 : 0;
				} else {
					double fade = Math.Clamp ((Math.Sqrt (distanceSquared) - fadeStart) / (fadeEnd - fadeStart), 0, 1);
					value = isSoft ? 1 - fade * fade * (3 - 2 * fade) : 1 - fade;
				}

				row[i] = Math.Max (row[i], (byte) (value * 255 + 0.5));
			}
		}

		coverage.Flush ();

		if (area.Width * area.Height < PARALLEL_THRESHOLD) {
			for (int y = area.Y; y < area.Y + area.Height; y++)
				StampRow (y);
		} else {
			Parallel.For (area.Y, area.Y + area.Height, StampRow);
		}

		coverage.MarkDirty ();

		return area;
	}
}
