using System;
using System.Linq;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Collects information about the pixels in a circle around each pixel. When moving to the next pixel,
/// only the pixels at the edge of the circle are processed.
/// </summary>
internal static class CircularWindow
{
	/// <summary>
	/// The information about the pixels that are currently inside of the circle.
	/// All colors have straight alpha.
	/// </summary>
	public interface IContent
	{
		void Clear ();
		void Add (ColorBgra color);
		void Remove (ColorBgra color);

		/// <summary>
		/// Calculates the new color for the pixel in the center of the circle.
		/// </summary>
		ColorBgra GetResult (ColorBgra center);
	}

	public static void Render<TContent> (
		TContent content,
		int radius,
		ImageSurface source,
		ImageSurface destination,
		RectangleI area)
		where TContent : struct, IContent
	{
		int width = source.Width;
		int height = source.Height;

		// The horizontal extent of the circle, depending on the vertical distance from the center.
		int[] extents = [.. Enumerable.Range (0, radius + 1).Select (v => (int) Math.Sqrt ((radius + 0.5) * (radius + 0.5) - v * v))];

		ReadOnlySpan<ColorBgra> sourceData = source.GetReadOnlyPixelData ();
		Span<ColorBgra> destinationData = destination.GetPixelData ();

		for (int y = area.Top; y <= area.Bottom; y++) {

			int top = Math.Max (0, y - radius);
			int bottom = Math.Min (height - 1, y + radius);

			content.Clear ();

			for (int row = top; row <= bottom; row++) {
				int extent = extents[Math.Abs (row - y)];
				int first = Math.Max (0, area.Left - extent);
				int last = Math.Min (width - 1, area.Left + extent);
				for (int column = first; column <= last; column++)
					content.Add (sourceData[row * width + column].ToStraightAlpha ());
			}

			for (int x = area.Left; x <= area.Right; x++) {

				int index = y * width + x;
				destinationData[index] = content.GetResult (sourceData[index].ToStraightAlpha ()).ToPremultipliedAlpha ();

				for (int row = top; row <= bottom; row++) {
					int extent = extents[Math.Abs (row - y)];

					int removed = x - extent;
					if (removed >= 0)
						content.Remove (sourceData[row * width + removed].ToStraightAlpha ());

					int added = x + extent + 1;
					if (added < width)
						content.Add (sourceData[row * width + added].ToStraightAlpha ());
				}
			}
		}
	}
}
