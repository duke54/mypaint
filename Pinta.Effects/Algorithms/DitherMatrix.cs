using System;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Linq;
using Pinta.Core;

namespace Pinta.Effects;

public enum DitherMatrixType
{
	[Caption ("Bayer 2x2")] Bayer2x2,
	[Caption ("Bayer 4x4")] Bayer4x4,
	[Caption ("Bayer 8x8")] Bayer8x8,
	[Caption ("Bayer 16x16")] Bayer16x16,
	[Caption ("Spiral 4x4")] Spiral4x4,
	[Caption ("Spiral 8x8")] Spiral8x8,
	[Caption ("Dual Spiral 4x4")] DualSpiral4x4,
	[Caption ("Dual Spiral 8x8")] DualSpiral8x8,
	[Caption ("Blue Noise 16x16")] BlueNoise16x16,
	[Caption ("Blue Noise 32x32")] BlueNoise32x32,
	[Caption ("Blue Noise 64x64")] BlueNoise64x64,
	[Caption ("White Noise 8x8")] WhiteNoise8x8,
	[Caption ("White Noise 16x16")] WhiteNoise16x16,
	[Caption ("White Noise 32x32")] WhiteNoise32x32,
	[Caption ("White Noise 64x64")] WhiteNoise64x64,
}

/// <summary>
/// Contains different thresholds for the pixels of a square, which is repeated in the image.
/// </summary>
internal sealed class DitherMatrix
{
	private const int CACHE_SIZE = 32;

	// It takes some time to create the large matrices.
	private static readonly ConcurrentDictionary<(DitherMatrixType, int), Lazy<DitherMatrix>> cache = [];

	private readonly double[] thresholds;
	private readonly int size;

	/// <param name="ranks">All numbers from 0 to size * size - 1</param>
	private DitherMatrix (int size, int[] ranks)
	{
		this.size = size;
		thresholds = Array.ConvertAll (ranks, rank => (rank + 0.5) / ranks.Length);
	}

	/// <param name="seed">Only used for the types with noise</param>
	public static DitherMatrix Get (DitherMatrixType type, int seed)
	{
		if (type < DitherMatrixType.BlueNoise16x16)
			seed = 0;

		if (cache.Count > CACHE_SIZE)
			cache.Clear ();

		return cache.GetOrAdd ((type, seed), _ => new (() => Create (type, seed))).Value;
	}

	public double GetThreshold (int x, int y)
		=> thresholds[y % size * size + x % size];

	private static DitherMatrix Create (DitherMatrixType type, int seed)
		=> type switch {
			DitherMatrixType.Bayer2x2 => new (2, CreateBayer (2)),
			DitherMatrixType.Bayer4x4 => new (4, CreateBayer (4)),
			DitherMatrixType.Bayer8x8 => new (8, CreateBayer (8)),
			DitherMatrixType.Bayer16x16 => new (16, CreateBayer (16)),
			DitherMatrixType.Spiral4x4 => new (4, CreateSpiral (4)),
			DitherMatrixType.Spiral8x8 => new (8, CreateSpiral (8)),
			DitherMatrixType.DualSpiral4x4 => new (4, CreateDualSpiral (4)),
			DitherMatrixType.DualSpiral8x8 => new (8, CreateDualSpiral (8)),
			DitherMatrixType.BlueNoise16x16 => new (16, CreateBlueNoise (16, seed)),
			DitherMatrixType.BlueNoise32x32 => new (32, CreateBlueNoise (32, seed)),
			DitherMatrixType.BlueNoise64x64 => new (64, CreateBlueNoise (64, seed)),
			DitherMatrixType.WhiteNoise8x8 => new (8, CreateWhiteNoise (8, seed)),
			DitherMatrixType.WhiteNoise16x16 => new (16, CreateWhiteNoise (16, seed)),
			DitherMatrixType.WhiteNoise32x32 => new (32, CreateWhiteNoise (32, seed)),
			DitherMatrixType.WhiteNoise64x64 => new (64, CreateWhiteNoise (64, seed)),
			_ => throw new InvalidEnumArgumentException (nameof (type), (int) type, typeof (DitherMatrixType)),
		};

	private static int[] CreateBayer (int size)
	{
		int[] ranks = new int[size * size];

		for (int y = 0; y < size; y++) {
			for (int x = 0; x < size; x++) {
				// The digits of the rank come from the digits of the position in the reverse order.
				int rank = 0;
				for (int bit = 1; bit < size; bit *= 2) {
					int right = (x & bit) != 0 ? 1 : 0;
					int bottom = (y & bit) != 0 ? 1 : 0;
					rank = 4 * rank + 2 * (right ^ bottom) + bottom;
				}
				ranks[y * size + x] = rank;
			}
		}

		return ranks;
	}

	/// <summary>
	/// The ranks follow a line from the outside to the middle, so that bright dots grow from the middle.
	/// </summary>
	private static int[] CreateSpiral (int size)
	{
		int[] ranks = new int[size * size];
		int left = 0, top = 0, right = size - 1, bottom = size - 1;
		int rank = 0;

		while (left <= right && top <= bottom) {
			for (int x = left; x <= right; x++) ranks[top * size + x] = rank++;
			top++;
			for (int y = top; y <= bottom; y++) ranks[y * size + right] = rank++;
			right--;
			for (int x = right; x >= left && top <= bottom; x--) ranks[bottom * size + x] = rank++;
			bottom--;
			for (int y = bottom; y >= top && left <= right; y--) ranks[y * size + left] = rank++;
			left++;
		}

		return ranks;
	}

	/// <summary>
	/// Bright and dark dots alternate like the fields of a chessboard.
	/// </summary>
	private static int[] CreateDualSpiral (int size)
	{
		int half = size / 2;
		int count = half * half;
		int[] spiral = CreateSpiral (half);
		int[] ranks = new int[size * size];

		for (int y = 0; y < size; y++) {
			for (int x = 0; x < size; x++) {
				int rank = spiral[y % half * half + x % half];
				int row = y / half;
				bool isBright = row == x / half;

				// The first half of the ranks belongs to the dark dots.
				ranks[y * size + x] = isBright
					? 2 * count + 2 * rank + row
					: 2 * (count - 1 - rank) + row;
			}
		}

		return ranks;
	}

	private static int[] CreateWhiteNoise (int size, int seed)
	{
		int[] ranks = [.. Enumerable.Range (0, size * size)];
		new Random (seed).Shuffle (ranks);
		return ranks;
	}

	/// <summary>
	/// Distributes the thresholds evenly but irregularly. This is the void-and-cluster method by Robert Ulichney.
	/// </summary>
	private static int[] CreateBlueNoise (int size, int seed)
	{
		int count = size * size;
		Random random = new (seed);

		// The influence of a point on its neighbors. The square is connected with its opposite sides.
		float[] influence = new float[count];
		for (int i = 0; i < count; i++) {
			int x = Math.Min (i % size, size - i % size);
			int y = Math.Min (i / size, size - i / size);
			influence[i] = MathF.Exp (-(x * x + y * y) / (2 * 1.5f * 1.5f));
		}

		bool[] points = new bool[count];
		float[] energy = new float[count];

		// --- Initial pattern

		int initialCount = Math.Max (1, count / 10);
		foreach (int index in Enumerable.Range (0, count).OrderBy (_ => random.Next ()).Take (initialCount))
			Toggle (points, energy, index);

		while (true) {
			int cluster = Find (points, energy, isPoint: true);
			Toggle (points, energy, cluster);
			int gap = Find (points, energy, isPoint: false);
			Toggle (points, energy, gap);
			if (gap == cluster)
				break;
		}

		// --- Ranks of the initial points

		int[] ranks = new int[count];
		bool[] remaining = (bool[]) points.Clone ();
		float[] remainingEnergy = (float[]) energy.Clone ();
		for (int rank = initialCount - 1; rank >= 0; rank--) {
			int cluster = Find (remaining, remainingEnergy, isPoint: true);
			Toggle (remaining, remainingEnergy, cluster);
			ranks[cluster] = rank;
		}

		// --- Ranks of the other points

		for (int rank = initialCount; rank < count; rank++) {
			int gap = Find (points, energy, isPoint: false);
			Toggle (points, energy, gap);
			ranks[gap] = rank;
		}

		return ranks;

		void Toggle (bool[] points, float[] energy, int index)
		{
			points[index] = !points[index];
			float sign = points[index] ? 1 : -1;
			int column = index % size;
			int row = index / size;

			for (int y = 0; y < size; y++) {
				int offsetY = (y - row + size) % size * size;
				for (int x = 0; x < size; x++)
					energy[y * size + x] += sign * influence[offsetY + (x - column + size) % size];
			}
		}

		// Finds the point with the closest neighbors, or the position with the largest distance from all points.
		static int Find (bool[] points, float[] energy, bool isPoint)
		{
			int result = -1;
			for (int i = 0; i < points.Length; i++) {
				if (points[i] != isPoint)
					continue;
				if (result < 0 || (isPoint ? energy[i] > energy[result] : energy[i] < energy[result]))
					result = i;
			}
			return result;
		}
	}
}
