using System;
using System.Threading.Tasks;

namespace Pinta.Effects;

/// <summary>
/// Calculates the distance between each pixel and the edge of a shape.
/// </summary>
/// <remarks>
/// The method is described in "Distance Transforms of Sampled Functions" by P. Felzenszwalb and
/// D. Huttenlocher (2012). Its time only depends on the number of pixels.
/// </remarks>
internal static class DistanceMap
{
	// Larger than each square of a distance, and still exact as a sum with one
	private const float FAR_AWAY = 1e12f;

	/// <summary>
	/// Returns the distance to the edge for all positions inside of the shape, and 0 for the other ones.
	/// </summary>
	/// <param name="opacity">The shape consists of the values that are at least 0.5.</param>
	public static float[] GetInnerDistances (float[] opacity, int width, int height, int threads)
	{
		float[] result = new float[opacity.Length];
		ParallelOptions options = new () { MaxDegreeOfParallelism = threads };

		// The square of the distance in the vertical direction
		Parallel.For (0, width, options, x => {
			int distance = height + width;
			for (int y = 0; y < height; y++) {
				distance = opacity[y * width + x] < 0.5f ? 0 : distance + 1;
				result[y * width + x] = distance;
			}
			distance = height + width;
			for (int y = height - 1; y >= 0; y--) {
				distance = opacity[y * width + x] < 0.5f ? 0 : distance + 1;
				float smallest = Math.Min (result[y * width + x], distance);
				result[y * width + x] = smallest >= height + width ? FAR_AWAY : smallest * smallest;
			}
		});

		// Each value belongs to a parabola. The result is the lowest one at each position.
		Parallel.For (0, height, options, y => {

			Span<float> row = result.AsSpan (y * width, width);
			float[] heights = row.ToArray ();
			int[] centers = new int[width];
			float[] starts = new float[width + 1];

			int last = 0;
			starts[0] = float.NegativeInfinity;
			starts[1] = float.PositiveInfinity;

			for (int x = 1; x < width; x++) {
				float start = GetIntersection (x, centers[last]);
				while (start <= starts[last]) {
					last--;
					start = GetIntersection (x, centers[last]);
				}
				last++;
				centers[last] = x;
				starts[last] = start;
				starts[last + 1] = float.PositiveInfinity;
			}

			int current = 0;
			for (int x = 0; x < width; x++) {
				while (starts[current + 1] < x)
					current++;
				float offset = x - centers[current];
				float distance = MathF.Sqrt (offset * offset + heights[centers[current]]);

				// The edge is between two pixels.
				row[x] = distance == 0 ? 0 : distance - 0.5f;
			}

			float GetIntersection (int right, int left)
				=> (float) ((heights[right] + (double) right * right - heights[left] - (double) left * left) / (2d * (right - left)));
		});

		return result;
	}
}
