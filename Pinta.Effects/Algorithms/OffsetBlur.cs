using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Replaces each pixel by the weighted average of pixels at fixed offsets. All pixels of a row are
/// calculated together for one offset after the other, so that the processor can calculate several of them at once.
/// </summary>
internal sealed class OffsetBlur
{
	private readonly record struct Offset (int X, int Y, float Weight);

	private readonly Offset[] offsets;

	/// <param name="points">
	/// The offsets of the samples. A sample between pixels is an average of the four pixels around it.
	/// </param>
	public OffsetBlur (IReadOnlyCollection<PointD> points)
	{
		Dictionary<PointI, double> weights = [];

		foreach (PointD point in points) {

			int left = (int) Math.Floor (point.X);
			int top = (int) Math.Floor (point.Y);
			double right_part = point.X - left;
			double bottom_part = point.Y - top;

			Add (left, top, (1 - right_part) * (1 - bottom_part));
			Add (left + 1, top, right_part * (1 - bottom_part));
			Add (left, top + 1, (1 - right_part) * bottom_part);
			Add (left + 1, top + 1, right_part * bottom_part);
		}

		offsets = [..
			from pair in weights
			orderby pair.Key.Y, pair.Key.X
			select new Offset (pair.Key.X, pair.Key.Y, (float) (pair.Value / points.Count))];

		void Add (int x, int y, double weight)
		{
			if (weight < 1e-6)
				return;
			PointI key = new (x, y);
			weights[key] = weights.GetValueOrDefault (key) + weight;
		}
	}

	/// <remarks>Offsets that are outside of the image are left out of the average.</remarks>
	public void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		const int CHANNELS = 4;

		int width = source.Width;
		int height = source.Height;
		ReadOnlySpan<ColorBgra> sourceData = source.GetReadOnlyPixelData ();
		Span<ColorBgra> destinationData = destination.GetPixelData ();

		float[] sumBuffer = ArrayPool<float>.Shared.Rent (area.Width * CHANNELS);
		float[] weightBuffer = ArrayPool<float>.Shared.Rent (area.Width + 1);
		Span<float> sums = sumBuffer.AsSpan (0, area.Width * CHANNELS);
		Span<float> weightChanges = weightBuffer.AsSpan (0, area.Width + 1);

		for (int y = area.Top; y <= area.Bottom; y++) {

			sums.Clear ();
			weightChanges.Clear ();

			foreach (Offset offset in offsets) {

				int row = y + offset.Y;
				int first = Math.Max (area.Left, -offset.X);
				int last = Math.Min (area.Right, width - 1 - offset.X);

				if (row < 0 || row >= height || first > last)
					continue;

				weightChanges[first - area.Left] += offset.Weight;
				weightChanges[last - area.Left + 1] -= offset.Weight;

				AddWeighted (
					MemoryMarshal.AsBytes (sourceData.Slice (row * width + first + offset.X, last - first + 1)),
					offset.Weight,
					sums.Slice ((first - area.Left) * CHANNELS, (last - first + 1) * CHANNELS));
			}

			Span<ColorBgra> destinationRow = destinationData.Slice (y * width + area.Left, area.Width);
			float weight = 0;

			for (int x = 0; x < destinationRow.Length; x++) {

				weight += weightChanges[x];

				if (weight < 1e-4f) {
					destinationRow[x] = ColorBgra.Transparent;
					continue;
				}

				ReadOnlySpan<float> sum = sums.Slice (x * CHANNELS, CHANNELS);
				float factor = 1 / weight;
				destinationRow[x] = ColorBgra.FromBgraClamped (
					sum[0] * factor + 0.5f,
					sum[1] * factor + 0.5f,
					sum[2] * factor + 0.5f,
					sum[3] * factor + 0.5f);
			}
		}

		ArrayPool<float>.Shared.Return (sumBuffer);
		ArrayPool<float>.Shared.Return (weightBuffer);
	}

	private static void AddWeighted (ReadOnlySpan<byte> values, float weight, Span<float> sums)
	{
		int position = 0;

		if (Vector256.IsHardwareAccelerated) {

			Vector256<float> factor = Vector256.Create (weight);
			ref byte first = ref MemoryMarshal.GetReference (values);
			ref float firstSum = ref MemoryMarshal.GetReference (sums);

			for (; position + Vector128<byte>.Count <= values.Length; position += Vector128<byte>.Count) {

				Vector256<ushort> widened = Vector256.WidenLower (Vector128.LoadUnsafe (ref first, (nuint) position).ToVector256Unsafe ());
				(Vector256<uint> lower, Vector256<uint> upper) = Vector256.Widen (widened);

				Vector256<float> a = Vector256.LoadUnsafe (ref firstSum, (nuint) position);
				Vector256<float> b = Vector256.LoadUnsafe (ref firstSum, (nuint) (position + Vector256<float>.Count));

				(a + Vector256.ConvertToSingle (lower.AsInt32 ()) * factor).StoreUnsafe (ref firstSum, (nuint) position);
				(b + Vector256.ConvertToSingle (upper.AsInt32 ()) * factor).StoreUnsafe (ref firstSum, (nuint) (position + Vector256<float>.Count));
			}
		}

		for (; position < values.Length; position++)
			sums[position] += values[position] * weight;
	}
}
