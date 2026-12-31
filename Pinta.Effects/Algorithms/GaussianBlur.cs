using System;
using System.Buffers;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Blurs an image with weights that decrease linearly with the distance, up to the radius. The weights
/// of both directions are multiplied, so the result is close to a real Gaussian blur.
/// </summary>
/// <remarks>
/// The time for each pixel does not depend on the radius. If n is the radius plus one, the weighted sum of
/// the next pixel differs from the current one by the sum of the n next pixels minus the sum of the n
/// previous pixels. This difference in turn changes by only three pixels from one position to the next one.
/// All sums are whole numbers, so there are no rounding errors that add up.
/// </remarks>
internal static class GaussianBlur
{
	/// <summary>
	/// The number of columns that are processed together, so that the needed rows fit into the cache of the processor.
	/// </summary>
	private const int MinimumStripWidth = 256;

	/// <param name="area">The pixels of the destination that are drawn.</param>
	public static void Render (ImageSurface source, ImageSurface destination, RectangleI area, int radiusX, int radiusY, int threads)
	{
		if (area.IsEmpty)
			return;

		if (radiusX <= 0 && radiusY <= 0) {
			source.CopyArea (destination, area);
			return;
		}

		source.Flush ();

		// Each strip also reads the columns on both sides of it.
		int stripWidth = Math.Max (MinimumStripWidth, 4 * radiusX);
		int strips = Math.Max (1, area.Width / stripWidth);

		Parallel.For (0, strips, new ParallelOptions { MaxDegreeOfParallelism = threads }, strip => {
			int left = area.X + (int) ((long) area.Width * strip / strips);
			int right = area.X + (int) ((long) area.Width * (strip + 1) / strips);
			RenderStrip (source, destination, new RectangleI (left, area.Y, right - left, area.Height), Math.Max (0, radiusX), Math.Max (0, radiusY));
		});
	}

	private static void RenderStrip (ImageSurface source, ImageSurface destination, RectangleI area, int radiusX, int radiusY)
	{
		int width = source.Width;
		int height = source.Height;
		ReadOnlySpan<ColorBgra> sourceData = source.GetReadOnlyPixelData ();
		Span<ColorBgra> destinationData = destination.GetPixelData ();

		int reach = radiusY + 1;
		int values = 4 * area.Width;
		int bufferedRows = 2 * reach + 1;

		// The rows keep as many fractions as possible, but the weighted sum of them has to fit into 32 bits.
		float rowScale = MathF.Min (256, MathF.Floor (uint.MaxValue / (255f * reach * reach)));

		float[] rowFactors = new float[area.Width];
		for (int x = 0; x < rowFactors.Length; x++)
			rowFactors[x] = rowScale / GetTotalWeight (area.X + x, radiusX, width);

		uint[] rows = ArrayPool<uint>.Shared.Rent (bufferedRows * values);
		uint[] sums = ArrayPool<uint>.Shared.Rent (values);
		uint[] changes = ArrayPool<uint>.Shared.Rent (values);
		uint[] empty = ArrayPool<uint>.Shared.Rent (values);
		Vector128<int>[] pixels = ArrayPool<Vector128<int>>.Shared.Rent (GetBufferLength (area.Width, radiusX));

		Array.Clear (sums, 0, values);
		Array.Clear (changes, 0, values);
		Array.Clear (empty, 0, values);

		int firstRow = Math.Max (0, area.Y - radiusY);
		int lastRow = Math.Min (height - 1, area.Bottom + radiusY);

		// Before the first row that has an influence, all sums are zero.
		for (int y = firstRow - reach - 1; y <= area.Bottom; y++) {

			if (y >= area.Y) {
				float factor = 1 / (rowScale * GetTotalWeight (y, radiusY, height));
				WriteRow (sums.AsSpan (0, values), factor, destinationData.Slice (y * width + area.X, area.Width));
			}

			int next = y + 1 + reach;
			if (next >= firstRow && next <= lastRow)
				BlurRow (sourceData.Slice (next * width, width), area.X, radiusX, rowFactors, pixels, GetRow (next));

			MoveDown (sums.AsSpan (0, values), changes.AsSpan (0, values), GetRow (next), GetRow (y + 1), GetRow (y + 1 - reach));
		}

		ArrayPool<uint>.Shared.Return (rows);
		ArrayPool<uint>.Shared.Return (sums);
		ArrayPool<uint>.Shared.Return (changes);
		ArrayPool<uint>.Shared.Return (empty);
		ArrayPool<Vector128<int>>.Shared.Return (pixels);

		// === Methods ===

		Span<uint> GetRow (int y)
			=> y < firstRow || y > lastRow
			? empty.AsSpan (0, values)
			: rows.AsSpan (y % bufferedRows * values, values);
	}

	/// <summary>
	/// The pixels outside of the image are ignored, so their weights are missing in the sum.
	/// </summary>
	private static float GetTotalWeight (int position, int radius, int length)
	{
		// The sum of 1, 2, ... n for the part that is missing on each side
		long missingBefore = Math.Max (0, radius - position);
		long missingAfter = Math.Max (0, radius - (length - 1 - position));
		long total = (radius + 1L) * (radius + 1L);
		return total - missingBefore * (missingBefore + 1) / 2 - missingAfter * (missingAfter + 1) / 2;
	}

	/// <summary>
	/// Blurs a part of a row in the horizontal direction.
	/// </summary>
	/// <param name="buffer">Memory for the pixels, with at least the length that is returned by <see cref="GetBufferLength"/>.</param>
	private static void BlurRow (ReadOnlySpan<ColorBgra> source, int left, int radius, ReadOnlySpan<float> factors, Vector128<int>[] buffer, Span<uint> result)
	{
		int reach = radius + 1;

		// The buffer contains the pixels that have an influence. The space on both sides of them is empty.
		Span<Vector128<int>> pixels = buffer.AsSpan (0, GetBufferLength (factors.Length, radius));
		int offset = 2 * reach - (left - radius);
		int from = Math.Max (0, left - radius);
		int to = Math.Min (source.Length, left + factors.Length + radius);

		pixels[..(from + offset)].Clear ();
		pixels[(to + offset)..].Clear ();

		for (int x = from; x < to; x++)
			pixels[x + offset] = Vector128.WidenLower (Vector128.WidenLower (Vector128.CreateScalar (source[x].BGRA).AsByte ())).AsInt32 ();

		Vector128<int> sum = Vector128<int>.Zero;
		Vector128<int> change = Vector128<int>.Zero;
		Vector128<float> half = Vector128.Create (0.5f);
		Span<Vector128<uint>> output = MemoryMarshal.Cast<uint, Vector128<uint>> (result);

		// Before the first pixel that has an influence, both sums are zero.
		for (int i = reach - 1; i < 3 * reach - 1; i++) {
			sum += change;
			change += pixels[i + 1 + reach] - 2 * pixels[i + 1] + pixels[i + 1 - reach];
		}

		ReadOnlySpan<Vector128<int>> entering = pixels.Slice (4 * reach, output.Length);
		ReadOnlySpan<Vector128<int>> center = pixels.Slice (3 * reach, output.Length);
		ReadOnlySpan<Vector128<int>> leaving = pixels.Slice (2 * reach, output.Length);

		for (int x = 0; x < output.Length; x++) {
			output[x] = Vector128.ConvertToInt32 (Vector128.ConvertToSingle (sum) * factors[x] + half).AsUInt32 ();
			sum += change;
			change += entering[x] - 2 * center[x] + leaving[x];
		}
	}

	private static int GetBufferLength (int columns, int radius) => columns + 4 * radius + 4;

	/// <summary>
	/// Changes the sums, which belong to one row, to the ones of the next row.
	/// </summary>
	/// <param name="entering">The row that is reached now.</param>
	/// <param name="center">The next row.</param>
	/// <param name="leaving">The row that is no longer reached.</param>
	private static void MoveDown (Span<uint> sums, Span<uint> changes, ReadOnlySpan<uint> entering, ReadOnlySpan<uint> center, ReadOnlySpan<uint> leaving)
	{
		// Values below zero are no problem, because the result of the calculation with 32 bits is still correct.
		Span<Vector<uint>> sum_vectors = MemoryMarshal.Cast<uint, Vector<uint>> (sums);
		Span<Vector<uint>> change_vectors = MemoryMarshal.Cast<uint, Vector<uint>> (changes)[..sum_vectors.Length];
		ReadOnlySpan<Vector<uint>> entering_vectors = MemoryMarshal.Cast<uint, Vector<uint>> (entering)[..sum_vectors.Length];
		ReadOnlySpan<Vector<uint>> center_vectors = MemoryMarshal.Cast<uint, Vector<uint>> (center)[..sum_vectors.Length];
		ReadOnlySpan<Vector<uint>> leaving_vectors = MemoryMarshal.Cast<uint, Vector<uint>> (leaving)[..sum_vectors.Length];

		for (int i = 0; i < sum_vectors.Length; i++) {
			Vector<uint> change = change_vectors[i];
			sum_vectors[i] += change;
			change_vectors[i] = change + entering_vectors[i] - center_vectors[i] - center_vectors[i] + leaving_vectors[i];
		}

		for (int i = sum_vectors.Length * Vector<uint>.Count; i < sums.Length; i++) {
			sums[i] += changes[i];
			changes[i] += entering[i] - 2 * center[i] + leaving[i];
		}
	}

	private static void WriteRow (ReadOnlySpan<uint> sums, float factor, Span<ColorBgra> destination)
	{
		ReadOnlySpan<Vector128<uint>> pixels = MemoryMarshal.Cast<uint, Vector128<uint>> (sums);
		Vector128<float> half = Vector128.Create (0.5f);

		int x = 0;
		Span<Vector128<byte>> groups = MemoryMarshal.Cast<ColorBgra, Vector128<byte>> (destination);

		for (int i = 0; i < groups.Length; i++, x += 4)
			groups[i] = Vector128.Narrow (
				Vector128.Narrow (Convert (pixels[x]), Convert (pixels[x + 1])),
				Vector128.Narrow (Convert (pixels[x + 2]), Convert (pixels[x + 3])));

		for (; x < destination.Length; x++) {
			Vector128<uint> color = Convert (pixels[x]);
			destination[x] = ColorBgra.FromBgra ((byte) color[0], (byte) color[1], (byte) color[2], (byte) color[3]);
		}

		Vector128<uint> Convert (Vector128<uint> sum)
			=> Vector128.ConvertToInt32 (Vector128.ConvertToSingle (sum) * factor + half).AsUInt32 ();
	}
}
