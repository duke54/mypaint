using System;
using System.Threading.Tasks;

namespace Pinta.Effects;

/// <summary>
/// Averages the values around every position. The time that is needed does not depend on the radius.
/// Positions outside of the area are ignored.
/// </summary>
internal static class BoxBlur
{
	private const int ColumnsPerTask = 64;

	/// <summary>
	/// Replaces every value with the average of a square with (2 * radius + 1) values on each side.
	/// </summary>
	public static void Apply (float[] values, int width, int height, int radius, int threads)
	{
		if (radius <= 0 || width == 0 || height == 0)
			return;

		ParallelOptions options = new () { MaxDegreeOfParallelism = threads };

		Parallel.For (0, height, options, y => BlurRow (values.AsSpan (y * width, width), radius));

		int columnBlocks = (width + ColumnsPerTask - 1) / ColumnsPerTask;

		Parallel.For (0, columnBlocks, options, block => {
			int left = block * ColumnsPerTask;
			BlurColumns (values, width, height, left, Math.Min (width, left + ColumnsPerTask), radius);
		});
	}

	/// <summary>
	/// Approximates a Gaussian blur by averaging three times. The radius is the distance after which
	/// a value has no more influence.
	/// </summary>
	public static void ApplySmooth (float[] values, int width, int height, int radius, int threads)
	{
		for (int pass = 0; pass < 3; pass++)
			Apply (values, width, height, (radius + 2 - pass) / 3, threads);
	}

	private static void BlurRow (Span<float> row, int radius)
	{
		float[] source = row.ToArray ();
		int width = source.Length;

		double sum = 0;
		int count = 0;

		for (int x = 0; x < Math.Min (radius, width); x++) {
			sum += source[x];
			count++;
		}

		for (int x = 0; x < width; x++) {

			if (x + radius < width) {
				sum += source[x + radius];
				count++;
			}

			if (x - radius > 0) {
				sum -= source[x - radius - 1];
				count--;
			}

			row[x] = (float) (sum / count);
		}
	}

	private static void BlurColumns (float[] values, int width, int height, int left, int right, int radius)
	{
		int blockWidth = right - left;

		// Copy the columns, because the values above the current row are still needed.
		float[] source = new float[blockWidth * height];
		for (int y = 0; y < height; y++)
			values.AsSpan (y * width + left, blockWidth).CopyTo (source.AsSpan (y * blockWidth));

		Span<double> sums = stackalloc double[blockWidth];
		sums.Clear ();
		int count = 0;

		for (int y = 0; y < Math.Min (radius, height); y++) {
			AddRow (sums, source.AsSpan (y * blockWidth, blockWidth));
			count++;
		}

		for (int y = 0; y < height; y++) {

			if (y + radius < height) {
				AddRow (sums, source.AsSpan ((y + radius) * blockWidth, blockWidth));
				count++;
			}

			if (y - radius > 0) {
				SubtractRow (sums, source.AsSpan ((y - radius - 1) * blockWidth, blockWidth));
				count--;
			}

			Span<float> row = values.AsSpan (y * width + left, blockWidth);
			for (int x = 0; x < row.Length; x++)
				row[x] = (float) (sums[x] / count);
		}
	}

	private static void AddRow (Span<double> sums, ReadOnlySpan<float> row)
	{
		for (int x = 0; x < sums.Length; x++)
			sums[x] += row[x];
	}

	private static void SubtractRow (Span<double> sums, ReadOnlySpan<float> row)
	{
		for (int x = 0; x < sums.Length; x++)
			sums[x] -= row[x];
	}
}
