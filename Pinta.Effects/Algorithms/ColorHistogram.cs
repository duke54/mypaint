using System;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Counts how often each value occurs in each of the four color channels.
/// </summary>
internal struct ColorHistogram
{
	private const int CHANNELS = 4;
	private const int VALUES = 256;

	private readonly int[] counts;

	public ColorHistogram ()
	{
		counts = new int[CHANNELS * VALUES];
	}

	public int Area { get; private set; }

	public void Clear ()
	{
		Array.Clear (counts);
		Area = 0;
	}

	[MethodImpl (MethodImplOptions.AggressiveInlining)]
	public void Add (ColorBgra color, int change)
	{
		int[] data = counts;
		data[color.B] += change;
		data[VALUES + color.G] += change;
		data[2 * VALUES + color.R] += change;
		data[3 * VALUES + color.A] += change;
		Area += change;
	}

	/// <summary>
	/// A value for each channel, together with the number of smaller values in the histogram.
	/// The number is updated for each change, which is faster than counting them for each pixel.
	/// </summary>
	public struct Marker
	{
		private Vector128<int> position;
		private Vector128<int> smaller;

		public void Clear ()
		{
			position = Vector128<int>.Zero;
			smaller = Vector128<int>.Zero;
		}

		[MethodImpl (MethodImplOptions.AggressiveInlining)]
		public void Add (Vector128<int> color)
			=> smaller -= Vector128.LessThan (color, position);

		[MethodImpl (MethodImplOptions.AggressiveInlining)]
		public void Remove (Vector128<int> color)
			=> smaller += Vector128.LessThan (color, position);

		/// <summary>
		/// Moves the marker to the lowest values with at least the given number of smaller values.
		/// </summary>
		/// <param name="minimum">If this is 0, the result is the smallest value in the histogram.</param>
		public ColorBgra Find (in ColorHistogram histogram, int minimum)
		{
			Span<byte> result = stackalloc byte[CHANNELS];

			for (int channel = 0; channel < CHANNELS; channel++) {

				ReadOnlySpan<int> counts = histogram.counts.AsSpan (channel * VALUES, VALUES);
				int value = position[channel];
				int count = smaller[channel];
				int required = Math.Max (1, minimum);

				while (value > 0 && count - counts[value - 1] >= required)
					count -= counts[--value];

				while (value < VALUES && count < required)
					count += counts[value++];

				position = position.WithElement (channel, value);
				smaller = smaller.WithElement (channel, count);
				result[channel] = (byte) Math.Clamp (minimum > 0 ? value : value - 1, 0, VALUES - 1);
			}

			return ColorBgra.FromBgra (result[0], result[1], result[2], result[3]);
		}

		/// <summary>
		/// Moves the marker to a color.
		/// </summary>
		/// <returns>The numbers of smaller values for blue, green, red and alpha</returns>
		public Vector128<int> MoveTo (in ColorHistogram histogram, ColorBgra color)
		{
			Vector128<int> target = Widen (color);

			for (int channel = 0; channel < CHANNELS; channel++) {

				ReadOnlySpan<int> counts = histogram.counts.AsSpan (channel * VALUES, VALUES);
				int value = position[channel];
				int count = smaller[channel];

				while (value > target[channel])
					count -= counts[--value];

				while (value < target[channel])
					count += counts[value++];

				smaller = smaller.WithElement (channel, count);
			}

			position = target;
			return smaller;
		}
	}

	[MethodImpl (MethodImplOptions.AggressiveInlining)]
	public static Vector128<int> Widen (ColorBgra color)
		=> Vector128.WidenLower (Vector128.WidenLower (Vector128.CreateScalarUnsafe (color.BGRA).AsByte ())).AsInt32 ();
}

/// <summary>
/// The content of a circle for effects that replace a color by a percentile of its surroundings.
/// </summary>
internal struct PercentileWindow (int percentile) : CircularWindow.IContent
{
	private ColorHistogram histogram = new ();
	private ColorHistogram.Marker marker;

	public void Clear ()
	{
		histogram.Clear ();
		marker.Clear ();
	}

	public void Add (ColorBgra color)
	{
		histogram.Add (color, 1);
		marker.Add (ColorHistogram.Widen (color));
	}

	public void Remove (ColorBgra color)
	{
		histogram.Add (color, -1);
		marker.Remove (ColorHistogram.Widen (color));
	}

	public ColorBgra GetResult (ColorBgra center, ColorBgra original)
		=> marker.Find (histogram, histogram.Area * percentile / 100).ToPremultipliedAlpha ();
}
