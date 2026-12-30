using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;

namespace Pinta.Core;

/// <param name="Palette">At most 256 colors with straight alpha</param>
/// <param name="Indices">The position in the palette for each pixel</param>
internal sealed record IndexedImage (Size Size, ImmutableArray<ColorBgra> Palette, byte[] Indices);

/// <summary>
/// Reduces the number of colors of an image.
/// </summary>
internal static class ImageQuantizer
{
	public const int MAXIMUM_DITHER_LEVEL = 8;

	// The colors for the palette are determined from a histogram with 5 bits per channel.
	private const int HISTOGRAM_BITS = 5;

	// The nearest color of the palette is stored for each color with 6 bits per channel.
	private const int LOOKUP_BITS = 6;

	private const int REFINEMENT_STEPS = 5;

	/// <summary>
	/// Creates an indexed image without any change of the colors, if the image has few enough colors.
	/// </summary>
	/// <param name="pixels">Colors with straight alpha</param>
	public static IndexedImage? CreateExact (ColorBgra[] pixels, Size size, int maxColors)
	{
		Dictionary<uint, byte> palette = [];
		byte[] indices = new byte[pixels.Length];

		uint lastColor = 0;
		byte lastIndex = 0;

		for (int i = 0; i < pixels.Length; i++) {

			uint color = pixels[i].BGRA;

			if (palette.Count == 0 || color != lastColor) {

				if (!palette.TryGetValue (color, out byte index)) {

					if (palette.Count == maxColors)
						return null;

					index = (byte) palette.Count;
					palette.Add (color, index);
				}

				lastColor = color;
				lastIndex = index;
			}

			indices[i] = lastIndex;
		}

		return new IndexedImage (
			size,
			[.. palette.OrderBy (pair => pair.Value).Select (pair => ColorBgra.FromUInt32 (pair.Key))],
			indices);
	}

	/// <param name="pixels">Colors with straight alpha</param>
	/// <param name="ditherLevel">0 (none) to <see cref="MAXIMUM_DITHER_LEVEL"/></param>
	/// <param name="alphaThreshold">
	/// Pixels with a lower alpha value become completely transparent. All other pixels become opaque.
	/// </param>
	public static IndexedImage Quantize (
		ColorBgra[] pixels,
		Size size,
		int maxColors,
		int ditherLevel,
		int alphaThreshold,
		CancellationToken cancellation)
	{
		ColorBgra[] opaque = new ColorBgra[pixels.Length];
		bool hasTransparency = false;

		for (int i = 0; i < pixels.Length; i++) {
			if (pixels[i].A < alphaThreshold)
				hasTransparency = true;
			else
				opaque[i] = ColorBgra.FromBgra (pixels[i].B, pixels[i].G, pixels[i].R, 255);
		}

		if (CreateExact (opaque, size, maxColors) is IndexedImage exact)
			return exact;

		cancellation.ThrowIfCancellationRequested ();

		ImmutableArray<ColorBgra> colors = CreatePalette (opaque, hasTransparency ? maxColors - 1 : maxColors, cancellation);

		if (hasTransparency)
			colors = colors.Insert (0, ColorBgra.Transparent);

		byte[] indices = ApplyPalette (
			opaque,
			size,
			colors,
			firstOpaque: hasTransparency ? 1 : 0,
			ditherLevel / (double) MAXIMUM_DITHER_LEVEL,
			cancellation);

		return new IndexedImage (size, colors, indices);
	}

	#region Palette

	/// <summary>
	/// Similar colors of the image.
	/// </summary>
	private readonly record struct Bin (double Weight, double B, double G, double R);

	private sealed class Box
	{
		public Box (Bin[] bins)
		{
			Bins = bins;

			double weight = bins.Sum (bin => bin.Weight);
			double b = bins.Sum (bin => bin.Weight * bin.B) / weight;
			double g = bins.Sum (bin => bin.Weight * bin.G) / weight;
			double r = bins.Sum (bin => bin.Weight * bin.R) / weight;

			double errorB = bins.Sum (bin => bin.Weight * (bin.B - b) * (bin.B - b));
			double errorG = bins.Sum (bin => bin.Weight * (bin.G - g) * (bin.G - g));
			double errorR = bins.Sum (bin => bin.Weight * (bin.R - r) * (bin.R - r));

			Average = new Bin (weight, b, g, r);
			Error = errorB + errorG + errorR;

			(Channel, ChannelAverage) =
				errorG >= errorR && errorG >= errorB ? ((Func<Bin, double>) (bin => bin.G), g)
				: errorR >= errorB ? (bin => bin.R, r)
				: (bin => bin.B, b);
		}

		public Bin[] Bins { get; }
		public Bin Average { get; }

		/// <summary>
		/// The sum of the squared differences to the average color.
		/// </summary>
		public double Error { get; }

		/// <summary>
		/// The channel with the largest differences.
		/// </summary>
		public Func<Bin, double> Channel { get; }
		public double ChannelAverage { get; }
	}

	/// <summary>
	/// Repeatedly divides the group of colors with the largest error, and improves the result afterwards.
	/// </summary>
	private static ImmutableArray<ColorBgra> CreatePalette (ColorBgra[] pixels, int maxColors, CancellationToken cancellation)
	{
		Bin[] bins = CreateHistogram (pixels);

		if (bins.Length == 0)
			return [ColorBgra.Black];

		List<Box> boxes = [new Box (bins)];

		while (boxes.Count < maxColors) {

			cancellation.ThrowIfCancellationRequested ();

			Box largest = boxes.MaxBy (box => box.Bins.Length > 1 ? box.Error : 0)!;

			Bin[] lower = [.. largest.Bins.Where (bin => largest.Channel (bin) <= largest.ChannelAverage)];
			Bin[] upper = [.. largest.Bins.Where (bin => largest.Channel (bin) > largest.ChannelAverage)];

			if (lower.Length == 0 || upper.Length == 0)
				break;

			boxes.Remove (largest);
			boxes.Add (new Box (lower));
			boxes.Add (new Box (upper));
		}

		Bin[] colors = [.. boxes.Select (box => box.Average)];

		for (int step = 0; step < REFINEMENT_STEPS; step++) {
			cancellation.ThrowIfCancellationRequested ();
			Refine (colors, bins);
		}

		return [.. colors.Select (color => ColorBgra.FromBgra (
			(byte) Math.Round (color.B),
			(byte) Math.Round (color.G),
			(byte) Math.Round (color.R),
			255))];
	}

	private static Bin[] CreateHistogram (ColorBgra[] pixels)
	{
		const int SHIFT = 8 - HISTOGRAM_BITS;

		(long Count, long B, long G, long R)[] histogram = new (long, long, long, long)[1 << (3 * HISTOGRAM_BITS)];

		foreach (ColorBgra pixel in pixels) {

			if (pixel.A == 0)
				continue;

			ref var entry = ref histogram[pixel.B >> SHIFT | pixel.G >> SHIFT << HISTOGRAM_BITS | pixel.R >> SHIFT << (2 * HISTOGRAM_BITS)];
			entry.Count++;
			entry.B += pixel.B;
			entry.G += pixel.G;
			entry.R += pixel.R;
		}

		return [.. histogram
			.Where (entry => entry.Count > 0)
			.Select (entry => new Bin (
				entry.Count,
				entry.B / (double) entry.Count,
				entry.G / (double) entry.Count,
				entry.R / (double) entry.Count))];
	}

	/// <summary>
	/// Assigns each bin to its nearest color, and replaces the colors by the averages of their bins.
	/// </summary>
	private static void Refine (Bin[] colors, Bin[] bins)
	{
		Bin[] sums = new Bin[colors.Length];

		foreach (Bin bin in bins) {

			int nearest = 0;
			double smallestDistance = double.MaxValue;

			for (int i = 0; i < colors.Length; i++) {

				double b = colors[i].B - bin.B;
				double g = colors[i].G - bin.G;
				double r = colors[i].R - bin.R;
				double distance = b * b + g * g + r * r;

				if (distance < smallestDistance) {
					smallestDistance = distance;
					nearest = i;
				}
			}

			Bin sum = sums[nearest];
			sums[nearest] = new Bin (
				sum.Weight + bin.Weight,
				sum.B + bin.Weight * bin.B,
				sum.G + bin.Weight * bin.G,
				sum.R + bin.Weight * bin.R);
		}

		for (int i = 0; i < colors.Length; i++)
			if (sums[i].Weight > 0)
				colors[i] = new Bin (sums[i].Weight, sums[i].B / sums[i].Weight, sums[i].G / sums[i].Weight, sums[i].R / sums[i].Weight);
	}

	#endregion

	/// <summary>
	/// Finds the color of the palette for each pixel. With dithering, the difference to the
	/// original color is distributed to the neighbors (Floyd-Steinberg).
	/// </summary>
	private static byte[] ApplyPalette (
		ColorBgra[] pixels,
		Size size,
		ImmutableArray<ColorBgra> palette,
		int firstOpaque,
		double ditherStrength,
		CancellationToken cancellation)
	{
		byte[] result = new byte[pixels.Length];
		short[] lookup = new short[1 << (3 * LOOKUP_BITS)];
		Array.Fill (lookup, (short) -1);

		// There is an additional pixel at both ends, so the borders don't need a special treatment.
		// Each pixel has the three channels blue, green, and red.
		float[] currentErrors = new float[3 * (size.Width + 2)];
		float[] nextErrors = new float[3 * (size.Width + 2)];
		float strength = (float) ditherStrength / 16;

		for (int y = 0; y < size.Height; y++) {

			cancellation.ThrowIfCancellationRequested ();

			// The direction changes with each row to avoid visible patterns.
			int direction = y % 2 == 0 ? 1 : -1;

			for (int step = 0; step < size.Width; step++) {

				int x = direction == 1 ? step : size.Width - 1 - step;
				ColorBgra pixel = pixels[y * size.Width + x];

				if (pixel.A == 0)
					continue; // The index of the transparent color is 0.

				int position = 3 * (x + 1);
				float b = Math.Clamp (pixel.B + currentErrors[position], 0, 255);
				float g = Math.Clamp (pixel.G + currentErrors[position + 1], 0, 255);
				float r = Math.Clamp (pixel.R + currentErrors[position + 2], 0, 255);

				int index = FindNearest (palette, firstOpaque, lookup, (int) b, (int) g, (int) r);
				result[y * size.Width + x] = (byte) index;

				if (strength == 0)
					continue;

				ColorBgra color = palette[index];
				int next = 3 * direction;

				DistributeError (position, (b - color.B) * strength);
				DistributeError (position + 1, (g - color.G) * strength);
				DistributeError (position + 2, (r - color.R) * strength);

				void DistributeError (int channel, float error)
				{
					currentErrors[channel + next] += error * 7;
					nextErrors[channel - next] += error * 3;
					nextErrors[channel] += error * 5;
					nextErrors[channel + next] += error;
				}
			}

			(currentErrors, nextErrors) = (nextErrors, currentErrors);
			Array.Clear (nextErrors);
		}

		return result;
	}

	private static int FindNearest (ImmutableArray<ColorBgra> palette, int firstOpaque, short[] lookup, int b, int g, int r)
	{
		const int SHIFT = 8 - LOOKUP_BITS;

		ref short entry = ref lookup[b >> SHIFT | g >> SHIFT << LOOKUP_BITS | r >> SHIFT << (2 * LOOKUP_BITS)];

		if (entry >= 0)
			return entry;

		int nearest = firstOpaque;
		int smallestDistance = int.MaxValue;

		for (int i = firstOpaque; i < palette.Length; i++) {

			int differenceB = palette[i].B - b;
			int differenceG = palette[i].G - g;
			int differenceR = palette[i].R - r;
			int distance = differenceB * differenceB + differenceG * differenceG + differenceR * differenceR;

			if (distance < smallestDistance) {
				smallestDistance = distance;
				nearest = i;
			}
		}

		entry = (short) nearest;
		return nearest;
	}
}
