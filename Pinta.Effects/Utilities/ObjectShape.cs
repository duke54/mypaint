using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// The opaque part of a layer, for effects that change the area next to its edge.
/// </summary>
internal static class ObjectShape
{
	/// <summary>
	/// Returns the opacity (0 to 1) of every pixel in an area, which can be larger than the canvas.
	/// </summary>
	/// <param name="cutAtCanvasEdge">
	/// If this is true, the area outside of the canvas is transparent. Otherwise, the object continues there.
	/// </param>
	public static float[] GetOpacity (ImageSurface source, RectangleI area, bool cutAtCanvasEdge, int threads)
	{
		float[] result = new float[area.Width * area.Height];
		int width = source.Width;
		int height = source.Height;

		Parallel.For (0, area.Height, new ParallelOptions { MaxDegreeOfParallelism = threads }, row => {

			int y = area.Y + row;
			if (cutAtCanvasEdge && (y < 0 || y >= height))
				return;

			ReadOnlySpan<ColorBgra> sourceRow = source.GetReadOnlyPixelData ().Slice (Math.Clamp (y, 0, height - 1) * width, width);
			Span<float> resultRow = result.AsSpan (row * area.Width, area.Width);

			for (int column = 0; column < resultRow.Length; column++) {
				int x = area.X + column;
				if (!cutAtCanvasEdge || (x >= 0 && x < width))
					resultRow[column] = sourceRow[Math.Clamp (x, 0, width - 1)].A / 255f;
			}
		});

		return result;
	}

	/// <summary>
	/// Returns the area with a border, whose width is the same on each side.
	/// </summary>
	public static RectangleI AddBorder (RectangleI area, int border)
		=> new (area.X - border, area.Y - border, area.Width + 2 * border, area.Height + 2 * border);
}
