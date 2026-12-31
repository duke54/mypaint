using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <param name="source">The pixels of the row that are inside of the area</param>
/// <param name="destination">The same part of the result</param>
internal delegate void PixelRowAction (int y, ReadOnlySpan<ColorBgra> source, Span<ColorBgra> destination);

/// <summary>
/// Draws effects whose pixels depend on their position.
/// </summary>
internal static class PixelRows
{
	/// <param name="threads">This should be 1 for effects that are tileable, since their parts are already drawn by several threads.</param>
	public static void Render (ImageSurface source, ImageSurface destination, RectangleI area, int threads, PixelRowAction action)
	{
		int width = source.Width;

		if (threads == 1) {
			for (int y = area.Top; y <= area.Bottom; y++)
				RenderRow (y);
		} else {
			Parallel.For (area.Top, area.Bottom + 1, new ParallelOptions { MaxDegreeOfParallelism = threads }, RenderRow);
		}

		void RenderRow (int y)
		{
			int start = y * width + area.Left;
			action (
				y,
				source.GetReadOnlyPixelData ().Slice (start, area.Width),
				destination.GetPixelData ().Slice (start, area.Width));
		}
	}
}
