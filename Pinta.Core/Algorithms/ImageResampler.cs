using System;
using System.Numerics;
using System.Threading.Tasks;
using Cairo;

namespace Pinta.Core;

/// <summary>
/// Resizes images with the filters that <see cref="ResamplingMode"/> describes.
/// </summary>
public static class ImageResampler
{
	/// <summary>
	/// The number of result rows that are calculated as one task.
	/// </summary>
	private const int BAND_HEIGHT = 32;

	/// <param name="gammaCorrection">
	/// Whether the pixels are averaged by their light intensity instead of their sRGB values.
	/// This preserves the brightness of fine details. It has no effect on <see cref="ResamplingMode.NearestNeighbor"/>.
	/// </param>
	/// <returns>A new surface with the resized image.</returns>
	public static ImageSurface Resize (
		ImageSurface source,
		Size newSize,
		ResamplingMode mode,
		bool gammaCorrection)
	{
		ImageSurface result = CairoExtensions.CreateImageSurface (Format.Argb32, newSize.Width, newSize.Height);

		source.Flush ();

		if (mode == ResamplingMode.NearestNeighbor)
			ResizeNearestNeighbor (source, result);
		else
			ResizeFiltered (source, result, mode, gammaCorrection);

		result.MarkDirty ();

		return result;
	}

	private static void ResizeNearestNeighbor (ImageSurface source, ImageSurface result)
	{
		int width = result.Width;
		int height = result.Height;
		int sourceWidth = source.Width;
		int sourceHeight = source.Height;

		int[] columns = new int[width];
		for (int x = 0; x < width; x++)
			columns[x] = NearestIndex (x, width, sourceWidth);

		Parallel.For (0, height, y => {
			ReadOnlySpan<ColorBgra> sourceRow = source.GetReadOnlyPixelData ().Slice (NearestIndex (y, height, sourceHeight) * sourceWidth, sourceWidth);
			Span<ColorBgra> resultRow = result.GetPixelData ().Slice (y * width, width);
			for (int x = 0; x < width; x++)
				resultRow[x] = sourceRow[columns[x]];
		});
	}

	/// <returns>The source pixel that contains the center of a result pixel.</returns>
	private static int NearestIndex (int index, int size, int sourceSize)
		=> (int) ((2L * index + 1) * sourceSize / (2L * size));

	private static void ResizeFiltered (
		ImageSurface source,
		ImageSurface result,
		ResamplingMode mode,
		bool gammaCorrection)
	{
		int width = result.Width;
		int height = result.Height;
		int sourceWidth = source.Width;

		FilterWeights horizontal = FilterWeights.Create (mode, sourceWidth, width);
		FilterWeights vertical = FilterWeights.Create (mode, source.Height, height);

		int bands = (height + BAND_HEIGHT - 1) / BAND_HEIGHT;

		Parallel.For (0, bands, band => {

			int firstRow = band * BAND_HEIGHT;
			int lastRow = Math.Min (firstRow + BAND_HEIGHT, height) - 1;

			// Source rows that are already resized to the new width.
			// Only the rows that are needed for one result row are kept.
			int cacheSize = vertical.MaximumCount;
			Vector4[] cache = new Vector4[cacheSize * width];
			int cachedRows = vertical.Starts[firstRow]; // Rows before this one are in the cache or not needed

			Vector4[] sourceRow = new Vector4[sourceWidth];
			Vector4[] sums = new Vector4[width];

			for (int y = firstRow; y <= lastRow; y++) {

				int start = vertical.Starts[y];
				ReadOnlySpan<float> weights = vertical.GetWeights (y);
				int end = start + weights.Length;

				for (int row = Math.Max (cachedRows, start); row < end; row++) {
					PixelConversion.Load (
						source.GetReadOnlyPixelData ().Slice (row * sourceWidth, sourceWidth),
						sourceRow,
						gammaCorrection);
					horizontal.Apply (sourceRow, cache.AsSpan ((row % cacheSize) * width, width));
				}

				cachedRows = Math.Max (cachedRows, end);

				Array.Clear (sums);

				for (int i = 0; i < weights.Length; i++) {
					ReadOnlySpan<Vector4> cachedRow = cache.AsSpan (((start + i) % cacheSize) * width, width);
					Vector4 weight = new (weights[i]);
					for (int x = 0; x < sums.Length; x++)
						sums[x] += cachedRow[x] * weight;
				}

				PixelConversion.Store (
					sums,
					result.GetPixelData ().Slice (y * width, width),
					gammaCorrection);
			}
		});
	}

	/// <summary>
	/// The source pixels, and their weights, that make up each result pixel of a row or column.
	/// </summary>
	private sealed class FilterWeights
	{
		private readonly float[] weights;
		private readonly int[] counts;

		/// <summary>
		/// The index of the first source pixel for each result pixel. These never decrease.
		/// </summary>
		public int[] Starts { get; }

		public int MaximumCount { get; }

		private FilterWeights (int[] starts, int[] counts, float[] weights, int maximumCount)
		{
			Starts = starts;
			this.counts = counts;
			this.weights = weights;
			MaximumCount = maximumCount;
		}

		public ReadOnlySpan<float> GetWeights (int index)
			=> weights.AsSpan (index * MaximumCount, counts[index]);

		public void Apply (ReadOnlySpan<Vector4> source, Span<Vector4> result)
		{
			for (int x = 0; x < result.Length; x++) {
				ReadOnlySpan<float> pixelWeights = GetWeights (x);
				ReadOnlySpan<Vector4> pixels = source.Slice (Starts[x], pixelWeights.Length);
				Vector4 sum = Vector4.Zero;
				for (int i = 0; i < pixelWeights.Length; i++)
					sum += pixels[i] * pixelWeights[i];
				result[x] = sum;
			}
		}

		public static FilterWeights Create (ResamplingMode mode, int sourceSize, int size)
		{
			// The number of source pixels for each result pixel
			double scale = sourceSize / (double) size;
			bool isReduction = scale > 1;

			if (mode == ResamplingMode.Fant && isReduction)
				return CreateAverage (sourceSize, size, scale);

			(Func<double, double> filter, double radius) = GetFilter (mode, isReduction);

			// The filter covers more source pixels when the image becomes smaller, so that no pixel is skipped.
			double stretch = isReduction && mode != ResamplingMode.BilinearLowQuality ? scale : 1;
			double support = radius * stretch;

			return Create (
				sourceSize,
				size,
				maximumCount: (int) Math.Ceiling (2 * support) + 1,
				getRange: index => {
					double center = (index + 0.5) * scale;
					return (center - support, center + support);
				},
				getWeight: (index, sourceIndex) => {
					double center = (index + 0.5) * scale;
					return filter (Math.Abs (sourceIndex + 0.5 - center) / stretch);
				});
		}

		/// <summary>
		/// Weights each source pixel by the part of it that a result pixel covers.
		/// </summary>
		private static FilterWeights CreateAverage (int sourceSize, int size, double scale)
			=> Create (
				sourceSize,
				size,
				maximumCount: (int) Math.Ceiling (scale) + 1,
				getRange: index => (index * scale, (index + 1) * scale),
				getWeight: (index, sourceIndex) =>
					Math.Max (0, Math.Min (sourceIndex + 1, (index + 1) * scale) - Math.Max (sourceIndex, index * scale)));

		private static FilterWeights Create (
			int sourceSize,
			int size,
			int maximumCount,
			Func<int, (double Start, double End)> getRange,
			Func<int, int, double> getWeight)
		{
			maximumCount = Math.Min (maximumCount, sourceSize);

			int[] starts = new int[size];
			int[] counts = new int[size];
			float[] weights = new float[size * maximumCount];
			double[] exactWeights = new double[maximumCount];

			for (int index = 0; index < size; index++) {

				(double rangeStart, double rangeEnd) = getRange (index);

				int start = Math.Clamp ((int) Math.Floor (rangeStart), 0, sourceSize - 1);
				int end = Math.Clamp ((int) Math.Ceiling (rangeEnd), start + 1, sourceSize);
				int count = Math.Min (end - start, maximumCount);

				double total = 0;
				for (int i = 0; i < count; i++) {
					exactWeights[i] = getWeight (index, start + i);
					total += exactWeights[i];
				}

				starts[index] = start;
				counts[index] = count;

				// The weights always add up to 1, so that areas with one color keep it, also at the edges.
				for (int i = 0; i < count; i++)
					weights[index * maximumCount + i] = (float) (exactWeights[i] / total);
			}

			return new (starts, counts, weights, maximumCount);
		}

		private static (Func<double, double> Filter, double Radius) GetFilter (ResamplingMode mode, bool isReduction)
			=> mode switch {
				ResamplingMode.Bilinear or
				ResamplingMode.BilinearLowQuality or
				ResamplingMode.Fant => (Triangle, 1),
				ResamplingMode.Bicubic => (d => Cubic (d, 0, 0.5), 2),
				ResamplingMode.BicubicSmooth => (d => Cubic (d, 1, 0), 2),
				ResamplingMode.Lanczos => (Lanczos3, 3),
				ResamplingMode.Adaptive when isReduction => (d => Cubic (d, 0, 0.75), 2),
				ResamplingMode.Adaptive => (Lanczos3, 3),
				_ => throw new ArgumentOutOfRangeException (nameof (mode)),
			};

		private static double Triangle (double distance)
			=> Math.Max (0, 1 - distance);

		/// <summary>
		/// The family of cubic filters by Mitchell and Netravali.
		/// </summary>
		private static double Cubic (double d, double b, double c)
			=> d switch {
				< 1 => ((12 - 9 * b - 6 * c) * d * d * d + (-18 + 12 * b + 6 * c) * d * d + (6 - 2 * b)) / 6,
				< 2 => ((-b - 6 * c) * d * d * d + (6 * b + 30 * c) * d * d + (-12 * b - 48 * c) * d + (8 * b + 24 * c)) / 6,
				_ => 0,
			};

		private static double Lanczos3 (double distance)
			=> distance switch {
				< 1e-9 => 1,
				< 3 => 3 * Math.Sin (Math.PI * distance) * Math.Sin (Math.PI * distance / 3) / (Math.PI * Math.PI * distance * distance),
				_ => 0,
			};
	}

	/// <summary>
	/// Converts between the pixels of a surface and vectors with (blue, green, red, alpha) from 0 to 1.
	/// The colors are premultiplied by alpha on both sides.
	/// </summary>
	private static class PixelConversion
	{
		private const int SRGB_STEPS = 65535;

		private static readonly float[] linear_values = CreateLinearValues ();
		private static readonly byte[] srgb_values = CreateSrgbValues ();

		private static float[] CreateLinearValues ()
		{
			float[] result = new float[256];
			for (int i = 0; i < result.Length; i++) {
				double value = i / 255.0;
				result[i] = (float) (value <= 0.04045 ? value / 12.92 : Math.Pow ((value + 0.055) / 1.055, 2.4));
			}
			return result;
		}

		private static byte[] CreateSrgbValues ()
		{
			byte[] result = new byte[SRGB_STEPS + 1];
			for (int i = 0; i < result.Length; i++) {
				double value = i / (double) SRGB_STEPS;
				double srgb = value <= 0.0031308 ? value * 12.92 : 1.055 * Math.Pow (value, 1 / 2.4) - 0.055;
				result[i] = (byte) Math.Round (srgb * 255);
			}
			return result;
		}

		public static void Load (ReadOnlySpan<ColorBgra> pixels, Span<Vector4> result, bool gammaCorrection)
		{
			for (int i = 0; i < pixels.Length; i++) {

				ColorBgra pixel = pixels[i];

				if (!gammaCorrection) {
					result[i] = new Vector4 (pixel.B, pixel.G, pixel.R, pixel.A) / 255;
					continue;
				}

				if (pixel.A == 0) {
					result[i] = Vector4.Zero;
					continue;
				}

				ColorBgra straight = pixel.ToStraightAlpha ();
				float alpha = pixel.A / 255f;
				result[i] = new Vector4 (
					linear_values[straight.B] * alpha,
					linear_values[straight.G] * alpha,
					linear_values[straight.R] * alpha,
					alpha);
			}
		}

		public static void Store (ReadOnlySpan<Vector4> values, Span<ColorBgra> result, bool gammaCorrection)
		{
			for (int i = 0; i < values.Length; i++) {

				// Filters with negative weights can exceed the valid range.
				float alpha = Math.Clamp (values[i].W, 0, 1);
				Vector4 value = Vector4.Clamp (values[i], Vector4.Zero, new Vector4 (alpha));

				byte alphaByte = ToByte (alpha);

				if (alphaByte == 0) {
					result[i] = ColorBgra.Zero;
					continue;
				}

				if (!gammaCorrection) {
					result[i] = ColorBgra.FromBgra (
						Math.Min (ToByte (value.X), alphaByte),
						Math.Min (ToByte (value.Y), alphaByte),
						Math.Min (ToByte (value.Z), alphaByte),
						alphaByte);
					continue;
				}

				Vector4 straight = value / alpha * SRGB_STEPS;
				result[i] = ColorBgra.FromBgra (
					srgb_values[Math.Min ((int) (straight.X + 0.5f), SRGB_STEPS)],
					srgb_values[Math.Min ((int) (straight.Y + 0.5f), SRGB_STEPS)],
					srgb_values[Math.Min ((int) (straight.Z + 0.5f), SRGB_STEPS)],
					alphaByte).ToPremultipliedAlpha ();
			}
		}

		private static byte ToByte (float value)
			=> (byte) (value * 255 + 0.5f);
	}
}
