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
	/// </summary>
	public interface IContent
	{
		void Clear ();
		void Add (ColorBgra color);
		void Remove (ColorBgra color);

		/// <summary>
		/// Calculates the new color for the pixel in the center of the circle.
		/// </summary>
		/// <param name="center">The color of this pixel, in the same format as the added colors</param>
		/// <param name="original">The color of this pixel in the source image</param>
		/// <returns>The new color with premultiplied alpha</returns>
		ColorBgra GetResult (ColorBgra center, ColorBgra original);
	}

	/// <summary>
	/// Converts all colors of an image in advance, because each of them is needed many times.
	/// </summary>
	public static ColorBgra[] GetStraightColors (ImageSurface source)
	{
		ReadOnlySpan<ColorBgra> sourceData = source.GetReadOnlyPixelData ();
		ColorBgra[] result = GC.AllocateUninitializedArray<ColorBgra> (sourceData.Length);
		for (int i = 0; i < result.Length; i++)
			result[i] = sourceData[i].A == 255 ? sourceData[i] : sourceData[i].ToStraightAlpha ();
		return result;
	}

	/// <param name="colors">The colors of the source image, usually from <see cref="GetStraightColors"/></param>
	public static void Render<TContent> (
		TContent content,
		int radius,
		ReadOnlySpan<ColorBgra> colors,
		ImageSurface source,
		ImageSurface destination,
		RectangleI area)
		where TContent : struct, IContent
	{
		int width = destination.Width;
		int height = destination.Height;

		// The horizontal extent of the circle, depending on the vertical distance from the center.
		int[] extents = [.. Enumerable.Range (0, radius + 1).Select (v => (int) Math.Sqrt ((radius + 0.5) * (radius + 0.5) - v * v))];

		ReadOnlySpan<ColorBgra> sourceData = source.GetReadOnlyPixelData ();
		Span<ColorBgra> destinationData = destination.GetPixelData ();

		// For each row in the circle, the positions of the pixels that will leave and enter it.
		int[] removedPositions = new int[2 * radius + 1];
		int[] addedPositions = new int[2 * radius + 1];

		for (int y = area.Top; y <= area.Bottom; y++) {

			int top = Math.Max (0, y - radius);
			int bottom = Math.Min (height - 1, y + radius);
			int rows = bottom - top + 1;

			content.Clear ();

			for (int i = 0; i < rows; i++) {

				int start = (top + i) * width;
				int extent = extents[Math.Abs (top + i - y)];
				int first = Math.Max (0, area.Left - extent);
				int last = Math.Min (width - 1, area.Left + extent);

				foreach (ColorBgra color in colors.Slice (start + first, last - first + 1))
					content.Add (color);

				removedPositions[i] = start - extent;
				addedPositions[i] = start + extent + 1;
			}

			Span<ColorBgra> destinationRow = destinationData.Slice (y * width, width);
			ReadOnlySpan<ColorBgra> centers = colors.Slice (y * width, width);
			ReadOnlySpan<ColorBgra> originals = sourceData.Slice (y * width, width);
			ReadOnlySpan<int> removed = removedPositions.AsSpan (0, rows);
			ReadOnlySpan<int> added = addedPositions.AsSpan (0, rows);

			for (int x = area.Left; x <= area.Right; x++) {

				destinationRow[x] = content.GetResult (centers[x], originals[x]);

				if (x >= radius) {
					foreach (int position in removed)
						content.Remove (colors[position + x]);
				} else {
					for (int i = 0; i < removed.Length; i++)
						if (removed[i] + x >= (top + i) * width)
							content.Remove (colors[removed[i] + x]);
				}

				if (x + radius + 1 < width) {
					foreach (int position in added)
						content.Add (colors[position + x]);
				} else {
					for (int i = 0; i < added.Length; i++)
						if (added[i] + x < (top + i + 1) * width)
							content.Add (colors[added[i] + x]);
				}
			}
		}
	}
}
