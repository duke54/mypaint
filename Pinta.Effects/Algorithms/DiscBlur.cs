using System;
using System.Buffers;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Replaces each pixel by the average of a circle around it, like a lens that is not in focus.
/// </summary>
internal static class DiscBlur
{
	private const int CHANNELS = 4;

	/// <remarks>
	/// The sums of two neighboring circles only differ by the pixels at the edge. These differences are
	/// calculated for all pixels of a row at once, for one row of the circle after the other.
	/// </remarks>
	public static void Render (ImageSurface source, ImageSurface destination, int radius, RectangleI area)
	{
		int width = source.Width;
		int height = source.Height;
		ReadOnlySpan<ColorBgra> sourceData = source.GetReadOnlyPixelData ();
		Span<ColorBgra> destinationData = destination.GetPixelData ();

		int[] changeBuffer = ArrayPool<int>.Shared.Rent (area.Width * CHANNELS);
		int[] countBuffer = ArrayPool<int>.Shared.Rent (area.Width + 1);
		Span<int> changes = changeBuffer.AsSpan (0, area.Width * CHANNELS);

		// The change of the number of pixels, and the change of this change
		Span<int> countChanges = countBuffer.AsSpan (0, area.Width + 1);

		for (int y = area.Top; y <= area.Bottom; y++) {

			changes.Clear ();
			countChanges.Clear ();

			Vector256<long> sum = Vector256<long>.Zero;
			long count = 0;

			for (int row = Math.Max (0, y - radius); row <= Math.Min (height - 1, y + radius); row++) {

				int extent = (int) Math.Sqrt ((radius + 0.5) * (radius + 0.5) - (row - y) * (row - y));
				ReadOnlySpan<ColorBgra> colors = sourceData.Slice (row * width, width);

				// The complete sum for the first pixel
				int left = Math.Max (0, area.Left - extent);
				int right = Math.Min (width - 1, area.Left + extent);
				count += right - left + 1;
				foreach (ColorBgra color in colors.Slice (left, right - left + 1))
					sum += Vector256.WidenLower (GetWeighted (color).ToVector256Unsafe ());

				// The pixels that enter the circle
				int last = Math.Min (area.Right, width - 1 - extent);
				if (last > area.Left) {
					AddWeighted (colors.Slice (area.Left + 1 + extent, last - area.Left), changes[CHANNELS..], isSubtracted: false);
					countChanges[1]++;
					countChanges[last - area.Left + 1]--;
				}

				// The pixels that leave the circle
				int first = Math.Max (area.Left + 1, extent + 1);
				if (first <= area.Right) {
					AddWeighted (colors.Slice (first - extent - 1, area.Right - first + 1), changes[((first - area.Left) * CHANNELS)..], isSubtracted: true);
					countChanges[first - area.Left]--;
				}
			}

			Span<ColorBgra> destinationRow = destinationData.Slice (y * width + area.Left, area.Width);
			int countChange = 0;

			for (int x = 0; x < destinationRow.Length; x++) {

				sum += Vector256.WidenLower (Vector128.Create<int> (changes.Slice (x * CHANNELS, CHANNELS)).ToVector256Unsafe ());
				countChange += countChanges[x];
				count += countChange;

				long divisor = count * 255;
				destinationRow[x] = ColorBgra.FromBgraClamped (
					(int) (sum[0] / divisor),
					(int) (sum[1] / divisor),
					(int) (sum[2] / divisor),
					(int) (sum[3] / divisor));
			}
		}

		ArrayPool<int>.Shared.Return (changeBuffer);
		ArrayPool<int>.Shared.Return (countBuffer);
	}

	// Colors are weighted by their opacity. The alpha channel is multiplied by the highest opacity, so that
	// the same divisor can be used for all channels.
	private static Vector128<int> GetWeighted (ColorBgra color)
		=> ColorHistogram.Widen (color) * Vector128.Create (color.A, color.A, color.A, 255);

	private static void AddWeighted (ReadOnlySpan<ColorBgra> colors, Span<int> sums, bool isSubtracted)
	{
		const int PIXELS = 4;
		int position = 0;

		if (Vector256.IsHardwareAccelerated) {

			ref byte first = ref MemoryMarshal.GetReference (MemoryMarshal.AsBytes (colors));
			ref int firstSum = ref MemoryMarshal.GetReference (sums);

			Vector256<ushort> alphaPositions = Vector256.Create ((ushort) 3, 3, 3, 3, 7, 7, 7, 7, 11, 11, 11, 11, 15, 15, 15, 15);
			Vector256<ushort> isAlpha = Vector256.Create (0xFFFF_0000_0000_0000).AsUInt16 ();
			Vector256<ushort> highest = Vector256.Create ((ushort) 255);

			for (; position + PIXELS <= colors.Length; position += PIXELS) {

				nuint offset = (nuint) (position * CHANNELS);
				Vector256<ushort> values = Vector256.WidenLower (Vector128.LoadUnsafe (ref first, offset).ToVector256Unsafe ());
				Vector256<ushort> weights = Vector256.ConditionalSelect (isAlpha, highest, Vector256.Shuffle (values, alphaPositions));

				// The products are smaller than 65536.
				(Vector256<uint> lower, Vector256<uint> upper) = Vector256.Widen (values * weights);

				Vector256<int> a = Vector256.LoadUnsafe (ref firstSum, offset);
				Vector256<int> b = Vector256.LoadUnsafe (ref firstSum, offset + (nuint) Vector256<int>.Count);

				a = isSubtracted ? a - lower.AsInt32 () : a + lower.AsInt32 ();
				b = isSubtracted ? b - upper.AsInt32 () : b + upper.AsInt32 ();

				a.StoreUnsafe (ref firstSum, offset);
				b.StoreUnsafe (ref firstSum, offset + (nuint) Vector256<int>.Count);
			}
		}

		for (; position < colors.Length; position++) {
			Span<int> sum = sums.Slice (position * CHANNELS, CHANNELS);
			Vector128<int> weighted = GetWeighted (colors[position]);
			(Vector128.Create<int> (sum) + (isSubtracted ? -weighted : weighted)).CopyTo (sum);
		}
	}
}
