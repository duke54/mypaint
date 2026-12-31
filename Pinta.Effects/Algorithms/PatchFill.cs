using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Fills an area so that each small part of it looks like some part of its surroundings.
/// </summary>
/// <remarks>
/// The filling starts with a very small version of the image, and is then repeated with larger ones
/// ("Space-Time Completion of Video" by Y. Wexler and others, 2007). Similar parts are found with the method from
/// "PatchMatch: A Randomized Correspondence Algorithm for Structural Image Editing" by C. Barnes and others (2009).
/// </remarks>
internal static class PatchFill
{
	/// <summary>
	/// The distance between the center of a patch and its edge.
	/// </summary>
	private const int PATCH_RADIUS = 3;

	/// <summary>
	/// The number of rows that are searched by one thread. The result does not depend on the number of threads.
	/// </summary>
	private const int BAND_HEIGHT = 32;

	public static void Render (
		ImageSurface source,
		ImageSurface mask,
		ImageSurface destination,
		RectangleI area,
		int searchDistance,
		int seed,
		int threads)
	{
		source.CopyArea (destination, area);

		RectangleI workArea = source.GetSurroundingArea (area, searchDistance);
		Level level = Level.Create (source, mask, workArea);

		if (!level.HasHole)
			return;

		// The smallest level is reached when the hole is about as large as one patch.
		List<Level> levels = [level];
		const int MIN_SIZE = 4 * PATCH_RADIUS;
		while (levels[^1].HasHole && levels[^1].GetHoleRadius (threads) > PATCH_RADIUS && Math.Min (levels[^1].Width, levels[^1].Height) >= 2 * MIN_SIZE)
			levels.Add (levels[^1].CreateHalf ());

		PointI[]? matches = null;
		for (int i = levels.Count - 1; i >= 0; i--) {
			Level current = levels[i];

			// All pixels of a small hole can disappear in the small versions of the image.
			if (!current.HasHole)
				continue;

			if (!current.FindSources ()) {
				current.FillFromEdge ();
				matches = null;
				continue;
			}

			// Fewer repetitions are needed for the large levels, because they begin with a good result.
			int repetitions = Math.Min (12, 3 + 3 * i);
			matches = current.Fill (matches, i + 1 < levels.Count ? levels[i + 1] : null, repetitions, seed + i, threads);
		}

		level.CopyHole (destination, area, workArea.Location, threads);
	}

	/// <summary>
	/// A version of the image with a certain size.
	/// </summary>
	private sealed class Level
	{
		private readonly Vector4[] colors;
		private readonly bool[] hole;
		private readonly bool[] is_empty; // Transparent pixels are not used for the filling
		private bool[] is_source = [];

		private Level (int width, int height)
		{
			Width = width;
			Height = height;
			colors = new Vector4[width * height];
			hole = new bool[width * height];
			is_empty = new bool[width * height];
		}

		public int Width { get; }
		public int Height { get; }
		public bool HasHole { get; private set; }

		public static Level Create (ImageSurface source, ImageSurface mask, RectangleI area)
		{
			Level result = new (area.Width, area.Height);
			ReadOnlySpan<ColorBgra> sourceData = source.GetReadOnlyPixelData ();
			ReadOnlySpan<ColorBgra> maskData = mask.GetReadOnlyPixelData ();
			int sourceWidth = source.Width;

			for (int y = 0; y < area.Height; y++) {
				for (int x = 0; x < area.Width; x++) {
					int sourceIndex = (y + area.Top) * sourceWidth + x + area.Left;
					int index = y * area.Width + x;
					ColorBgra color = sourceData[sourceIndex];
					result.colors[index] = new (color.B, color.G, color.R, color.A);
					result.hole[index] = maskData[sourceIndex].A > 0;
					result.is_empty[index] = color.A == 0;
				}
			}

			result.HasHole = result.hole.Contains (true);
			return result;
		}

		/// <summary>
		/// Returns a version with half of the size. A pixel only belongs to the hole if there is no known color for it.
		/// </summary>
		public Level CreateHalf ()
		{
			Level result = new ((Width + 1) / 2, (Height + 1) / 2);

			for (int y = 0; y < result.Height; y++) {
				for (int x = 0; x < result.Width; x++) {

					Vector4 sum = Vector4.Zero;
					int count = 0;
					bool isEmpty = true;

					for (int sourceY = 2 * y; sourceY < Math.Min (2 * y + 2, Height); sourceY++) {
						for (int sourceX = 2 * x; sourceX < Math.Min (2 * x + 2, Width); sourceX++) {
							int sourceIndex = sourceY * Width + sourceX;
							if (hole[sourceIndex])
								continue;
							sum += colors[sourceIndex];
							count++;
							isEmpty &= is_empty[sourceIndex];
						}
					}

					int index = y * result.Width + x;
					result.hole[index] = count == 0;
					result.is_empty[index] = count > 0 && isEmpty;
					result.HasHole |= count == 0;
					if (count > 0)
						result.colors[index] = sum / count;
				}
			}

			return result;
		}

		/// <returns>The largest distance between a pixel in the hole and the edge of the hole</returns>
		public float GetHoleRadius (int threads)
		{
			float[] opacity = [.. hole.Select (isHole => isHole ? 1f : 0f)];
			return DistanceMap.GetInnerDistances (opacity, Width, Height, threads).Max ();
		}

		/// <summary>
		/// Finds the centers of all patches that are completely known.
		/// </summary>
		/// <returns>Whether there is at least one</returns>
		public bool FindSources ()
		{
			is_source = new bool[hole.Length];

			// The number of unusable pixels in the rectangle between the corner of the image and each position
			int[] sums = new int[(Width + 1) * (Height + 1)];
			for (int y = 0; y < Height; y++) {
				int rowSum = 0;
				for (int x = 0; x < Width; x++) {
					int index = y * Width + x;
					if (hole[index] || is_empty[index])
						rowSum++;
					sums[(y + 1) * (Width + 1) + x + 1] = sums[y * (Width + 1) + x + 1] + rowSum;
				}
			}

			bool result = false;
			for (int y = PATCH_RADIUS; y < Height - PATCH_RADIUS; y++) {
				for (int x = PATCH_RADIUS; x < Width - PATCH_RADIUS; x++) {
					int top = (y - PATCH_RADIUS) * (Width + 1);
					int bottom = (y + PATCH_RADIUS + 1) * (Width + 1);
					int left = x - PATCH_RADIUS;
					int right = x + PATCH_RADIUS + 1;
					if (sums[bottom + right] - sums[bottom + left] - sums[top + right] + sums[top + left] == 0)
						result = is_source[y * Width + x] = true;
				}
			}
			return result;
		}

		/// <summary>
		/// Gives each pixel of the hole the average color of its neighbors, from the edge to the center.
		/// </summary>
		public void FillFromEdge ()
		{
			bool[] unknown = [.. hole];
			List<int> remaining = [.. Enumerable.Range (0, hole.Length).Where (i => hole[i])];

			while (remaining.Count > 0) {

				List<(int Index, Vector4 Color)> filled = [];

				foreach (int index in remaining) {
					Vector4 sum = Vector4.Zero;
					int count = 0;
					int centerX = index % Width;
					int centerY = index / Width;
					for (int y = Math.Max (0, centerY - 1); y <= Math.Min (Height - 1, centerY + 1); y++) {
						for (int x = Math.Max (0, centerX - 1); x <= Math.Min (Width - 1, centerX + 1); x++) {
							if (unknown[y * Width + x])
								continue;
							sum += colors[y * Width + x];
							count++;
						}
					}
					if (count > 0)
						filled.Add ((index, sum / count));
				}

				// This happens if the hole is the whole image.
				if (filled.Count == 0)
					return;

				foreach ((int index, Vector4 color) in filled) {
					colors[index] = color;
					unknown[index] = false;
				}

				remaining.RemoveAll (i => !unknown[i]);
			}
		}

		/// <param name="smallMatches">The result of the smaller level</param>
		/// <returns>
		/// The center of the most similar source patch for each position. It is only valid for the positions next to the hole.
		/// </returns>
		public PointI[] Fill (PointI[]? smallMatches, Level? smaller, int repetitions, int seed, int threads)
		{
			PointI[] sources = GetSources ();
			PointI[] targets = GetTargets ();
			PointI[] matches = new PointI[hole.Length];
			float[] distances = new float[hole.Length];

			Random random = new (seed);
			foreach (PointI target in targets) {
				int index = target.Y * Width + target.X;
				matches[index] = GetSmallMatch (target) is PointI match && IsSource (match)
					? match
					: sources[random.Next (sources.Length)];
			}

			if (smallMatches is null || smaller is null)
				FillFromEdge ();
			else
				Vote (matches, null, threads);

			ILookup<int, PointI> rows = targets.ToLookup (target => target.Y);

			for (int i = 0; i < repetitions; i++) {
				Search (rows, matches, distances, seed * 31 + i, threads);
				Vote (matches, distances, threads);
			}

			return matches;

			PointI? GetSmallMatch (PointI target)
			{
				if (smallMatches is null || smaller is null)
					return null;

				PointI small = smallMatches[target.Y / 2 * smaller.Width + target.X / 2];
				return new (2 * small.X + target.X % 2, 2 * small.Y + target.Y % 2);
			}
		}

		private bool IsSource (PointI position)
			=> position.X >= 0 && position.X < Width && position.Y >= 0 && position.Y < Height && is_source[position.Y * Width + position.X];

		private PointI[] GetSources ()
			=> [.. Enumerable.Range (0, is_source.Length).Where (i => is_source[i]).Select (i => new PointI (i % Width, i / Width))];

		/// <summary>
		/// Returns the centers of all patches that contain a part of the hole.
		/// </summary>
		private PointI[] GetTargets ()
		{
			bool[] isTarget = new bool[hole.Length];

			for (int y = 0; y < Height; y++)
				for (int x = 0; x < Width; x++) {
					if (!hole[y * Width + x])
						continue;
					int left = Math.Max (0, x - PATCH_RADIUS);
					int right = Math.Min (Width - 1, x + PATCH_RADIUS);
					for (int targetY = Math.Max (0, y - PATCH_RADIUS); targetY <= Math.Min (Height - 1, y + PATCH_RADIUS); targetY++)
						isTarget.AsSpan (targetY * Width + left, right - left + 1).Fill (true);
				}

			return [.. Enumerable.Range (0, isTarget.Length).Where (i => isTarget[i]).Select (i => new PointI (i % Width, i / Width))];
		}

		/// <summary>
		/// Improves the matches, by trying the ones of the neighbors and some random positions.
		/// </summary>
		private void Search (ILookup<int, PointI> rows, PointI[] matches, float[] distances, int seed, int threads)
		{
			const int PASSES = 4;
			ParallelOptions options = new () { MaxDegreeOfParallelism = threads };

			Parallel.ForEach (rows, options, row => {
				foreach (PointI target in row)
					distances[target.Y * Width + target.X] = GetDistance (target, matches[target.Y * Width + target.X], float.MaxValue);
			});

			for (int pass = 0; pass < PASSES; pass++) {

				bool isForward = pass % 2 == 0;

				// The bands are moved, so that good matches can spread over their borders.
				int offset = pass % 4 < 2 ? 0 : BAND_HEIGHT / 2;
				int bandCount = Height / BAND_HEIGHT + 2;
				int passSeed = seed * PASSES + pass;

				Parallel.For (0, bandCount, options, band => {

					int first = Math.Max (0, band * BAND_HEIGHT - offset);
					int last = Math.Min (Height, (band + 1) * BAND_HEIGHT - offset) - 1;
					Random random = new (passSeed * 7919 + band);

					for (int i = first; i <= last; i++) {
						int y = isForward ? i : last - (i - first);
						IEnumerable<PointI> row = rows[y];
						foreach (PointI target in isForward ? row : row.Reverse ())
							Improve (target, isForward ? -1 : 1, first, last, random);
					}
				});
			}

			void Improve (PointI target, int neighbor, int first, int last, Random random)
			{
				int index = target.Y * Width + target.X;
				PointI best = matches[index];
				float bestDistance = distances[index];

				// The neighbors that were already improved in this pass
				if (target.X + neighbor >= 0 && target.X + neighbor < Width && matches[index + neighbor] is var horizontal && horizontal != PointI.Zero)
					Try (horizontal with { X = horizontal.X - neighbor });

				if (target.Y + neighbor >= first && target.Y + neighbor <= last && matches[index + neighbor * Width] is var vertical && vertical != PointI.Zero)
					Try (vertical with { Y = vertical.Y - neighbor });

				for (int radius = Math.Max (Width, Height); radius >= 1; radius /= 2)
					Try (new (best.X + random.Next (-radius, radius + 1), best.Y + random.Next (-radius, radius + 1)));

				matches[index] = best;
				distances[index] = bestDistance;

				void Try (PointI candidate)
				{
					if (candidate == best || !IsSource (candidate))
						return;

					float distance = GetDistance (target, candidate, bestDistance);
					if (distance >= bestDistance)
						return;

					best = candidate;
					bestDistance = distance;
				}
			}
		}

		/// <summary>
		/// Returns the difference of two patches, or any larger value than the limit if the limit is exceeded.
		/// </summary>
		private float GetDistance (PointI target, PointI source, float limit)
		{
			float sum = 0;
			int left = Math.Max (-PATCH_RADIUS, -target.X);
			int right = Math.Min (PATCH_RADIUS, Width - 1 - target.X);
			int top = Math.Max (-PATCH_RADIUS, -target.Y);
			int bottom = Math.Min (PATCH_RADIUS, Height - 1 - target.Y);

			for (int y = top; y <= bottom && sum < limit; y++) {
				ReadOnlySpan<Vector4> targetRow = colors.AsSpan ((target.Y + y) * Width + target.X + left, right - left + 1);
				ReadOnlySpan<Vector4> sourceRow = colors.AsSpan ((source.Y + y) * Width + source.X + left, right - left + 1);
				for (int x = 0; x < targetRow.Length; x++)
					sum += Vector4.DistanceSquared (targetRow[x], sourceRow[x]);
			}
			return sum;
		}

		/// <summary>
		/// Replaces each pixel of the hole by the average of the pixels that are suggested by the patches around it.
		/// </summary>
		/// <param name="distances">If this is null, all patches have the same influence.</param>
		private void Vote (PointI[] matches, float[]? distances, int threads)
		{
			// The typical difference of similar patches. Less similar ones have only a small influence.
			const float SCALE = (2 * PATCH_RADIUS + 1) * (2 * PATCH_RADIUS + 1) * 4 * 8 * 8;

			Vector4[] result = new Vector4[hole.Length];

			Parallel.For (0, Height, new ParallelOptions { MaxDegreeOfParallelism = threads }, y => {
				for (int x = 0; x < Width; x++) {

					int index = y * Width + x;
					if (!hole[index])
						continue;

					Vector4 sum = Vector4.Zero;
					float weights = 0;

					for (int centerY = Math.Max (0, y - PATCH_RADIUS); centerY <= Math.Min (Height - 1, y + PATCH_RADIUS); centerY++) {
						for (int centerX = Math.Max (0, x - PATCH_RADIUS); centerX <= Math.Min (Width - 1, x + PATCH_RADIUS); centerX++) {
							int center = centerY * Width + centerX;
							PointI match = matches[center];
							float weight = distances is null ? 1 : 1 / (1 + distances[center] / SCALE * (distances[center] / SCALE)) + 1e-6f;
							sum += weight * colors[(match.Y + y - centerY) * Width + match.X + x - centerX];
							weights += weight;
						}
					}

					result[index] = sum / weights;
				}
			});

			for (int i = 0; i < hole.Length; i++)
				if (hole[i])
					colors[i] = result[i];
		}

		public void CopyHole (ImageSurface destination, RectangleI area, PointI position, int threads)
		{
			int destinationWidth = destination.Width;

			Parallel.For (0, Height, new ParallelOptions { MaxDegreeOfParallelism = threads }, y => {
				Span<ColorBgra> data = destination.GetPixelData ();
				for (int x = 0; x < Width; x++) {
					if (!hole[y * Width + x] || !area.Contains (x + position.X, y + position.Y))
						continue;
					Vector4 color = colors[y * Width + x];
					data[(y + position.Y) * destinationWidth + x + position.X] = ColorBgra.FromBgraClamped (color.X + 0.5f, color.Y + 0.5f, color.Z + 0.5f, color.W + 0.5f);
				}
			});
		}
	}
}
