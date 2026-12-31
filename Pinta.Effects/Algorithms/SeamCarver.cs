using System;
using System.Numerics;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Removes connected lines of pixels that are similar to their neighbors.
/// </summary>
/// <remarks>
/// The method is described in "Seam Carving for Content-Aware Image Resizing" by S. Avidan and A. Shamir (2007).
/// </remarks>
internal sealed class SeamCarver
{
	private readonly ColorBgra[] colors;
	private readonly int stride;
	private readonly int height;
	private int width;

	public SeamCarver (ImageSurface source, RectangleI area)
	{
		stride = width = area.Width;
		height = area.Height;
		colors = new ColorBgra[width * height];

		ReadOnlySpan<ColorBgra> data = source.GetReadOnlyPixelData ();
		int sourceWidth = source.Width;
		for (int y = 0; y < height; y++)
			data.Slice ((area.Top + y) * sourceWidth + area.Left, width).CopyTo (colors.AsSpan (y * stride));
	}

	private SeamCarver (int width, int height)
	{
		stride = this.width = width;
		this.height = height;
		colors = new ColorBgra[width * height];
	}

	public ReadOnlySpan<ColorBgra> GetRow (int y)
		=> colors.AsSpan (y * stride, width);

	/// <returns>A copy in which the rows are the columns of this image.</returns>
	public SeamCarver Transpose ()
	{
		SeamCarver result = new (height, width);
		for (int y = 0; y < height; y++)
			for (int x = 0; x < width; x++)
				result.colors[x * result.stride + y] = colors[y * stride + x];
		return result;
	}

	/// <summary>
	/// Removes one pixel of each row for each of the columns.
	/// </summary>
	public void RemoveColumns (int count)
	{
		// The values have a border on each side, which is never chosen.
		const int BORDER = 1;
		const int NEVER = int.MaxValue / 2;

		int sumStride = stride + 2 * BORDER + Vector<int>.Count;
		int[] energies = new int[stride * height];
		int[] sums = new int[sumStride * height];
		int[] seam = new int[height];

		for (int y = 0; y < height; y++)
			for (int x = 0; x < width; x++)
				energies[y * stride + x] = GetEnergy (x, y);

		for (int i = 0; i < count && width > 1; i++) {
			FindSeam ();
			RemoveSeam ();
		}

		// Finds the line from the top to the bottom with the lowest sum of energies.
		void FindSeam ()
		{
			for (int y = 0; y < height; y++) {

				Span<int> row = sums.AsSpan (y * sumStride, sumStride);
				ReadOnlySpan<int> energyRow = energies.AsSpan (y * stride, width);
				row[0] = NEVER;

				if (y == 0) {
					energyRow.CopyTo (row[BORDER..]);
				} else {
					ReadOnlySpan<int> previous = sums.AsSpan ((y - 1) * sumStride, sumStride);
					int x = 0;

					for (; x <= width - Vector<int>.Count; x += Vector<int>.Count) {
						Vector<int> smallest = Vector.Min (
							new Vector<int> (previous[(x + BORDER)..]),
							Vector.Min (new Vector<int> (previous[x..]), new Vector<int> (previous[(x + 2 * BORDER)..])));
						(smallest + new Vector<int> (energyRow[x..])).CopyTo (row[(x + BORDER)..]);
					}

					for (; x < width; x++)
						row[x + BORDER] = energyRow[x] + Math.Min (previous[x + BORDER], Math.Min (previous[x], previous[x + 2 * BORDER]));
				}

				row[width + BORDER] = NEVER;
			}

			ReadOnlySpan<int> last = sums.AsSpan ((height - 1) * sumStride + BORDER, width);
			int position = 0;
			for (int x = 1; x < width; x++)
				if (last[x] < last[position])
					position = x;

			seam[height - 1] = position;
			for (int y = height - 2; y >= 0; y--) {
				ReadOnlySpan<int> row = sums.AsSpan (y * sumStride + BORDER - 1, width + 2);
				int next = position;
				if (row[position] < row[next + 1])
					next = position - 1;
				if (row[position + 2] < row[next + 1])
					next = position + 1;
				seam[y] = position = next;
			}
		}

		void RemoveSeam ()
		{
			for (int y = 0; y < height; y++) {
				int start = y * stride + seam[y];
				int length = width - seam[y] - 1;
				Array.Copy (colors, start + 1, colors, start, length);
				Array.Copy (energies, start + 1, energies, start, length);
			}

			width--;

			// Only the pixels next to the removed ones have new neighbors.
			for (int y = 0; y < height; y++)
				for (int x = Math.Max (0, seam[y] - 2); x <= Math.Min (width - 1, seam[y] + 1); x++)
					energies[y * stride + x] = GetEnergy (x, y);
		}
	}

	/// <summary>
	/// Returns the difference between the neighbors of a pixel.
	/// </summary>
	private int GetEnergy (int x, int y)
	{
		ColorBgra left = colors[y * stride + Math.Max (0, x - 1)];
		ColorBgra right = colors[y * stride + Math.Min (width - 1, x + 1)];
		ColorBgra top = colors[Math.Max (0, y - 1) * stride + x];
		ColorBgra bottom = colors[Math.Min (height - 1, y + 1) * stride + x];
		return GetDifference (left, right) + GetDifference (top, bottom);

		static int GetDifference (ColorBgra a, ColorBgra b)
			=> Math.Abs (a.B - b.B) + Math.Abs (a.G - b.G) + Math.Abs (a.R - b.R) + Math.Abs (a.A - b.A);
	}
}
