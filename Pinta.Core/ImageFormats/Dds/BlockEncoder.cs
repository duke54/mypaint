using System;
using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;

namespace Pinta.Core;

/// <summary>
/// Creates blocks of 4x4 pixels with the compressed formats BC1 to BC5 and BC7.
///
/// Each block contains the endpoints of a line in the color space, and the position on this line for each pixel.
/// The first line follows the main direction in which the colors of the block differ. Then the positions and
/// the line are improved alternately.
/// </summary>
internal static class BlockEncoder
{
	private const int PIXELS_PER_BLOCK = BlockDecoder.PIXELS_PER_BLOCK;
	private const int REFINEMENT_STEPS = 4;

	#region Lines

	private static Vector4 ToVector (ColorBgra color)
		=> new (color.R, color.G, color.B, color.A);

	/// <summary>
	/// Finds the line with the smallest distance from the colors.
	/// </summary>
	private static (Vector4 Start, Vector4 End) FitLine (ReadOnlySpan<Vector4> colors)
	{
		Vector4 average = Vector4.Zero;
		foreach (Vector4 color in colors)
			average += color;
		average /= colors.Length;

		var (direction, _) = GetMainDirection (colors, average);

		float minimum = 0, maximum = 0;
		foreach (Vector4 color in colors) {
			float position = Vector4.Dot (color - average, direction);
			minimum = Math.Min (minimum, position);
			maximum = Math.Max (maximum, position);
		}

		return (average + minimum * direction, average + maximum * direction);
	}

	/// <returns>The direction with the largest variance, and the part of the variance in all other directions.</returns>
	private static (Vector4 Direction, float Remainder) GetMainDirection (ReadOnlySpan<Vector4> colors, Vector4 average)
	{
		Vector4 x = Vector4.Zero, y = Vector4.Zero, z = Vector4.Zero, w = Vector4.Zero;

		foreach (Vector4 color in colors) {
			Vector4 difference = color - average;
			x += difference.X * difference;
			y += difference.Y * difference;
			z += difference.Z * difference;
			w += difference.W * difference;
		}

		float total = x.X + y.Y + z.Z + w.W;
		if (total == 0)
			return (Vector4.Zero, 0);

		// Repeated multiplications with the covariance matrix result in the eigenvector with the largest eigenvalue.
		Vector4 direction = x.X >= y.Y && x.X >= z.Z && x.X >= w.W ? x : y.Y >= z.Z && y.Y >= w.W ? y : z.Z >= w.W ? z : w;
		float variance = 0;

		for (int i = 0; i < 6; i++) {
			direction = Vector4.Normalize (direction);
			Vector4 next = direction.X * x + direction.Y * y + direction.Z * z + direction.W * w;
			variance = Vector4.Dot (direction, next);
			direction = next;
		}

		return (Vector4.Normalize (direction), Math.Max (0, total - variance));
	}

	/// <summary>
	/// Finds the best endpoints for known positions on the line (least squares).
	/// </summary>
	private static bool TryImproveLine (ReadOnlySpan<Vector4> colors, ReadOnlySpan<float> positions, out Vector4 start, out Vector4 end)
	{
		float aa = 0, ab = 0, bb = 0;
		Vector4 ac = Vector4.Zero, bc = Vector4.Zero;

		for (int i = 0; i < colors.Length; i++) {
			float b = positions[i];
			float a = 1 - b;
			aa += a * a;
			ab += a * b;
			bb += b * b;
			ac += a * colors[i];
			bc += b * colors[i];
		}

		float determinant = aa * bb - ab * ab;

		if (Math.Abs (determinant) < 1e-4f) {
			start = end = Vector4.Zero;
			return false; // All pixels have the same position.
		}

		Vector4 white = new (255);
		start = Vector4.Clamp ((bb * ac - ab * bc) / determinant, Vector4.Zero, white);
		end = Vector4.Clamp ((aa * bc - ab * ac) / determinant, Vector4.Zero, white);
		return true;
	}

	#endregion

	#region BC1 to BC5

	/// <summary>
	/// For each value of a channel, the two endpoints with 5 or 6 bits for which the value at one third is most similar.
	/// </summary>
	private static readonly Lazy<ImmutableArray<(int Near, int Far)>> single_values_5 = new (() => CreateSingleValues (5));
	private static readonly Lazy<ImmutableArray<(int Near, int Far)>> single_values_6 = new (() => CreateSingleValues (6));

	private static ImmutableArray<(int Near, int Far)> CreateSingleValues (int bits)
	{
		int count = 1 << bits;

		return [..
			Enumerable.Range (0, 256).Select (value => (
				from near in Enumerable.Range (0, count)
				from far in Enumerable.Range (0, count)
				let result = (2 * BlockDecoder.ExpandBits (near, bits) + BlockDecoder.ExpandBits (far, bits) + 1) / 3
				orderby Math.Abs (result - value), Math.Abs (near - far)
				select (near, far)).First ())];
	}

	/// <summary>
	/// The square roots of the parts of red, green, and blue in the brightness of a color (Rec. 709)
	/// </summary>
	private static readonly Vector4 perceptual_weights = Vector4.SquareRoot (new Vector4 (0.2126f, 0.7152f, 0.0722f, 1));

	/// <param name="colors">16 colors. Only red, green, and blue are saved.</param>
	/// <param name="opaque">Whether each pixel is opaque. This is ignored if the block always has four colors.</param>
	public static void EncodeColors (ReadOnlySpan<ColorBgra> colors, ReadOnlySpan<bool> opaque, bool hasFourColors, DdsEncodingOptions options, Span<byte> block)
	{
		Vector4 weights = options.IsPerceptual ? perceptual_weights : Vector4.One;
		Span<Vector4> vectors = stackalloc Vector4[PIXELS_PER_BLOCK];
		int count = 0;
		bool isSingleColor = true;

		for (int i = 0; i < PIXELS_PER_BLOCK; i++) {
			if (!hasFourColors && !opaque[i])
				continue;
			vectors[count] = ToVector (colors[i]) with { W = 0 };
			isSingleColor &= vectors[count] == vectors[0];
			count++;
		}

		if (count == 0) {
			WriteColorBlock (block, 0, 0, uint.MaxValue);
			return;
		}

		vectors = vectors[..count];

		if (count < PIXELS_PER_BLOCK) {
			EncodeTransparentColors (colors, opaque, vectors, weights, block);
			return;
		}

		if (isSingleColor) {
			var red = single_values_5.Value[(int) vectors[0].X];
			var green = single_values_6.Value[(int) vectors[0].Y];
			var blue = single_values_5.Value[(int) vectors[0].Z];
			WriteColorBlock (
				block,
				(ushort) (red.Near << 11 | green.Near << 5 | blue.Near),
				(ushort) (red.Far << 11 | green.Far << 5 | blue.Far),
				0xAAAAAAAA); // The third color of the palette
			return;
		}

		ReadOnlySpan<float> positions = [0, 1, 1 / 3f, 2 / 3f];

		if (options.HasDithering) {
			EncodeDitheredColors (vectors, positions, weights, block);
			return;
		}

		var (first, second, indices) = FindColorLine (vectors, positions, weights, hasFourColors: true);
		WriteColorBlock (block, first, second, indices);
	}

	private static void EncodeTransparentColors (ReadOnlySpan<ColorBgra> colors, ReadOnlySpan<bool> opaque, ReadOnlySpan<Vector4> opaqueColors, Vector4 weights, Span<byte> block)
	{
		ReadOnlySpan<float> positions = [0, 1, 0.5f];
		var (first, second, opaqueIndices) = FindColorLine (opaqueColors, positions, weights, hasFourColors: false);

		uint indices = 0;
		int next = 0;

		for (int i = 0; i < PIXELS_PER_BLOCK; i++) {
			uint index = 3; // Transparent
			if (opaque[i]) {
				index = opaqueIndices >> 2 * next++ & 3;
				// The order of the endpoints indicates that one of the colors is transparent.
				if (first > second && index < 2)
					index = 1 - index;
			}
			indices |= index << 2 * i;
		}

		BinaryPrimitives.WriteUInt16LittleEndian (block, Math.Min (first, second));
		BinaryPrimitives.WriteUInt16LittleEndian (block[2..], Math.Max (first, second));
		BinaryPrimitives.WriteUInt32LittleEndian (block[4..], indices);
	}

	/// <summary>
	/// Compensates the error of each pixel with the other pixels of the block, which avoids visible steps in gradients.
	/// </summary>
	private static void EncodeDitheredColors (Span<Vector4> colors, ReadOnlySpan<float> positions, Vector4 weights, Span<byte> block)
	{
		// The colors differ less than the steps between two endpoints in slow gradients.
		// With dithered colors, the line is long enough to contain colors on both sides.
		Span<Vector4> ditheredColors = stackalloc Vector4[PIXELS_PER_BLOCK];
		Span<Vector4> errors = stackalloc Vector4[PIXELS_PER_BLOCK];
		Vector4 maximum = new (31, 63, 31, 1);

		for (int i = 0; i < PIXELS_PER_BLOCK; i++) {
			Vector4 color = colors[i] + errors[i];
			ditheredColors[i] = Vector4.Clamp (Vector4.Round (color * maximum / 255), Vector4.Zero, maximum) * 255 / maximum;
			DistributeError (errors, i, color - ditheredColors[i]);
		}

		var (first, second, _) = FindColorLine (ditheredColors, positions, weights, hasFourColors: true);

		Span<ColorBgra> palette = stackalloc ColorBgra[4];
		BlockDecoder.CreateColorPalette (first, second, palette, hasFourColors: true);

		errors.Clear ();
		uint indices = 0;

		for (int i = 0; i < PIXELS_PER_BLOCK; i++) {
			Vector4 color = colors[i] + errors[i];
			var (index, _) = FindNearestColor (color, palette, weights);
			DistributeError (errors, i, color - (ToVector (palette[index]) with { W = 0 }));
			indices |= (uint) index << 2 * i;
		}

		WriteColorBlock (block, first, second, indices);
	}

	/// <summary>
	/// Distributes the error of a pixel to the next pixels in a block of 4x4 pixels (Floyd-Steinberg).
	/// </summary>
	private static void DistributeError (Span<Vector4> errors, int index, Vector4 error)
	{
		int x = index % 4;

		if (x < 3)
			errors[index + 1] += error * (7 / 16f);

		if (index >= 12)
			return;

		if (x > 0)
			errors[index + 3] += error * (3 / 16f);
		errors[index + 4] += error * (5 / 16f);
		if (x < 3)
			errors[index + 5] += error * (1 / 16f);
	}

	private static (int Index, float Distance) FindNearestColor (Vector4 color, ReadOnlySpan<ColorBgra> palette, Vector4 weights)
	{
		float smallest = float.PositiveInfinity;
		int index = 0;

		for (int i = 0; i < palette.Length; i++) {
			float distance = ((color - (ToVector (palette[i]) with { W = 0 })) * weights).LengthSquared ();
			if (distance < smallest) {
				smallest = distance;
				index = i;
			}
		}

		return (index, smallest);
	}

	/// <param name="positions">The position on the line for each color of the palette</param>
	/// <param name="weights">The importance of the channels</param>
	private static (ushort First, ushort Second, uint Indices) FindColorLine (ReadOnlySpan<Vector4> colors, ReadOnlySpan<float> positions, Vector4 weights, bool hasFourColors)
	{
		Span<Vector4> weightedColors = stackalloc Vector4[colors.Length];
		for (int i = 0; i < colors.Length; i++)
			weightedColors[i] = colors[i] * weights;

		Span<ColorBgra> palette = stackalloc ColorBgra[4];
		Span<float> colorPositions = stackalloc float[colors.Length];

		(ushort, ushort, uint) best = default;
		float bestError = float.PositiveInfinity;

		var (start, end) = FitLine (weightedColors);
		start /= weights;
		end /= weights;

		for (int step = 0; step < REFINEMENT_STEPS; step++) {

			ushort first = ReduceColor (start);
			ushort second = ReduceColor (end);
			BlockDecoder.CreateColorPalette (first, second, palette, hasFourColors);

			uint indices = 0;
			float error = 0;

			for (int i = 0; i < colors.Length; i++) {

				var (index, distance) = FindNearestColor (colors[i], palette[..positions.Length], weights);

				error += distance;
				indices |= (uint) index << 2 * i;
				colorPositions[i] = positions[index];
			}

			if (error >= bestError)
				break;

			best = (first, second, indices);
			bestError = error;

			if (error == 0 || !TryImproveLine (colors, colorPositions, out start, out end))
				break;
		}

		return best;
	}

	private static ushort ReduceColor (Vector4 color)
		=> (ushort) (Reduce (color.X, 31) << 11 | Reduce (color.Y, 63) << 5 | Reduce (color.Z, 31));

	private static int Reduce (float value, int maximum)
		=> Math.Clamp ((int) MathF.Round (value * maximum / 255), 0, maximum);

	/// <summary>
	/// Writes a block with four colors. The first color must be larger as a number, because the block would have a transparent color otherwise.
	/// </summary>
	private static void WriteColorBlock (Span<byte> block, ushort first, ushort second, uint indices)
	{
		if (first < second) {
			(first, second) = (second, first);
			indices ^= 0x55555555;
		} else if (first == second && indices != uint.MaxValue) {
			indices = 0;
		}

		BinaryPrimitives.WriteUInt16LittleEndian (block, first);
		BinaryPrimitives.WriteUInt16LittleEndian (block[2..], second);
		BinaryPrimitives.WriteUInt32LittleEndian (block[4..], indices);
	}

	/// <summary>
	/// Writes the alpha channel of BC2.
	/// </summary>
	public static void EncodeSmallAlpha (ReadOnlySpan<byte> values, Span<byte> block)
	{
		for (int i = 0; i < PIXELS_PER_BLOCK; i += 2)
			block[i / 2] = (byte) ((values[i] + 8) / 17 | (values[i + 1] + 8) / 17 << 4);
	}

	/// <summary>
	/// Writes the alpha channel of BC3, or one of the channels of BC4 and BC5.
	/// </summary>
	public static void EncodeChannel (ReadOnlySpan<byte> values, Span<byte> block, bool isSigned)
	{
		int minimum = 255, maximum = 0;
		int innerMinimum = 255, innerMaximum = 0;

		foreach (byte value in values) {
			minimum = Math.Min (minimum, value);
			maximum = Math.Max (maximum, value);

			if (value is not (0 or 255)) {
				innerMinimum = Math.Min (innerMinimum, value);
				innerMaximum = Math.Max (innerMaximum, value);
			}
		}

		// Either eight values between the endpoints, or six values together with 0 and 255
		int error = TryEndpoints (values, ToStored (maximum), ToStored (minimum), out ulong indices);
		Write (block, ToStored (maximum), ToStored (minimum), indices);

		if (error > 0 && innerMinimum <= innerMaximum && (minimum == 0 || maximum == 255)
			&& TryEndpoints (values, ToStored (innerMinimum), ToStored (innerMaximum), out ulong innerIndices) < error)
			Write (block, ToStored (innerMinimum), ToStored (innerMaximum), innerIndices);

		byte ToStored (int value)
			=> isSigned ? (byte) (sbyte) Math.Round (value * 254 / 255.0 - 127) : (byte) value;

		int TryEndpoints (ReadOnlySpan<byte> values, byte first, byte second, out ulong indices)
		{
			Span<byte> palette = stackalloc byte[8];
			BlockDecoder.CreateChannelPalette (first, second, palette, isSigned);

			indices = 0;
			int error = 0;

			for (int i = 0; i < PIXELS_PER_BLOCK; i++) {

				int smallest = int.MaxValue;
				int index = 0;

				for (int j = 0; j < palette.Length; j++) {
					int difference = Math.Abs (values[i] - palette[j]);
					if (difference < smallest) {
						smallest = difference;
						index = j;
					}
				}

				error += smallest * smallest;
				indices |= (ulong) index << 3 * i;
			}

			return error;
		}

		static void Write (Span<byte> block, byte first, byte second, ulong indices)
			=> BinaryPrimitives.WriteUInt64LittleEndian (block, first | (ulong) second << 8 | indices << 16);
	}

	#endregion

	#region BC7

	private const int PARTITIONS = 64;

	/// <summary>
	/// The endpoints and indices of the pixels of one subset
	/// </summary>
	private unsafe struct Bc7Line
	{
		public fixed byte Start[4];
		public fixed byte End[4];
		public int StartLowBit;
		public int EndLowBit;
		public fixed byte Indices[PIXELS_PER_BLOCK];
		public float Error;
	}

	/// <param name="partitionCount">
	/// How many patterns are tried that divide the block into two parts with different lines.
	/// A higher number results in a better quality, but needs more time.
	/// </param>
	public static void EncodeBc7 (ReadOnlySpan<ColorBgra> colors, int partitionCount, Span<byte> block)
	{
		Span<Vector4> vectors = stackalloc Vector4[PIXELS_PER_BLOCK];
		bool isOpaque = true;

		for (int i = 0; i < PIXELS_PER_BLOCK; i++) {
			vectors[i] = ToVector (colors[i]);
			isOpaque &= colors[i].A == 255;
		}

		// Mode 6: one line with 16 colors, including the alpha channel
		Bc7Line single = FindBc7Line (vectors, colorBits: 7, indexBits: 4, LowBits.PerEndpoint);

		// Mode 1: two lines with 8 opaque colors
		if (isOpaque && single.Error > 0 && partitionCount > 0) {

			Span<int> partitions = stackalloc int[Math.Min (partitionCount, PARTITIONS)];
			FindPartitions (vectors, partitions);

			Bc7Line bestFirst = default, bestSecond = default;
			int bestPartition = -1;
			float bestError = single.Error;

			Span<Vector4> first = stackalloc Vector4[PIXELS_PER_BLOCK];
			Span<Vector4> second = stackalloc Vector4[PIXELS_PER_BLOCK];

			foreach (int partition in partitions) {

				Split (vectors, partition, first, second, out int firstCount);

				Bc7Line firstLine = FindBc7Line (first[..firstCount], colorBits: 6, indexBits: 3, LowBits.PerLine);
				if (firstLine.Error >= bestError)
					continue;

				Bc7Line secondLine = FindBc7Line (second[..(PIXELS_PER_BLOCK - firstCount)], colorBits: 6, indexBits: 3, LowBits.PerLine);

				if (firstLine.Error + secondLine.Error < bestError) {
					bestError = firstLine.Error + secondLine.Error;
					bestFirst = firstLine;
					bestSecond = secondLine;
					bestPartition = partition;
				}
			}

			if (bestPartition >= 0) {
				WriteMode1 (bestFirst, bestSecond, bestPartition, block);
				return;
			}
		}

		// Mode 5: a line with 4 colors, and 4 alpha values that don't depend on the colors
		if (!isOpaque && single.Error > 0) {

			Bc7Line colorLine = FindSeparateBc7Line (vectors, new Vector4 (1, 1, 1, 0), colorBits: 7);
			Bc7Line alphaLine = FindSeparateBc7Line (vectors, new Vector4 (0, 0, 0, 1), colorBits: 8);

			if (colorLine.Error + alphaLine.Error < single.Error) {
				WriteMode5 (colorLine, alphaLine, block);
				return;
			}
		}

		WriteMode6 (single, block);
	}

	private static Bc7Line FindSeparateBc7Line (ReadOnlySpan<Vector4> colors, Vector4 channels, int colorBits)
	{
		Span<Vector4> reducedColors = stackalloc Vector4[PIXELS_PER_BLOCK];
		for (int i = 0; i < PIXELS_PER_BLOCK; i++)
			reducedColors[i] = colors[i] * channels;

		return FindBc7Line (reducedColors, colorBits, indexBits: 2, LowBits.None);
	}

	private static void Split (ReadOnlySpan<Vector4> colors, int partition, Span<Vector4> first, Span<Vector4> second, out int firstCount)
	{
		firstCount = 0;
		int secondCount = 0;

		for (int i = 0; i < PIXELS_PER_BLOCK; i++) {
			if (BlockDecoder.GetBc7Subset (2, partition, i) == 0)
				first[firstCount++] = colors[i];
			else
				second[secondCount++] = colors[i];
		}
	}

	/// <summary>
	/// Finds the patterns for which the colors of both parts are close to a line.
	/// </summary>
	private static void FindPartitions (ReadOnlySpan<Vector4> colors, Span<int> result)
	{
		Span<Vector4> first = stackalloc Vector4[PIXELS_PER_BLOCK];
		Span<Vector4> second = stackalloc Vector4[PIXELS_PER_BLOCK];
		Span<float> distances = stackalloc float[PARTITIONS];
		Span<int> partitions = stackalloc int[PARTITIONS];

		for (int partition = 0; partition < PARTITIONS; partition++) {
			Split (colors, partition, first, second, out int firstCount);
			distances[partition] = GetDistance (first[..firstCount]) + GetDistance (second[..(PIXELS_PER_BLOCK - firstCount)]);
			partitions[partition] = partition;
		}

		distances.Sort (partitions);
		partitions[..result.Length].CopyTo (result);

		static float GetDistance (ReadOnlySpan<Vector4> colors)
		{
			Vector4 average = Vector4.Zero;
			foreach (Vector4 color in colors)
				average += color;
			return GetMainDirection (colors, average / colors.Length).Remainder;
		}
	}

	private enum LowBits
	{
		None,
		PerLine,
		PerEndpoint,
	}

	private static unsafe Bc7Line FindBc7Line (ReadOnlySpan<Vector4> colors, int colorBits, int indexBits, LowBits mode)
	{
		ReadOnlySpan<byte> weights = BlockDecoder.GetBc7Weights (indexBits);
		Span<Vector4> palette = stackalloc Vector4[weights.Length];
		Span<float> positions = stackalloc float[colors.Length];
		bool hasAlpha = mode != LowBits.PerLine;
		int additionalBits = mode == LowBits.None ? 0 : 1;

		Bc7Line best = new () { Error = float.PositiveInfinity };
		var (start, end) = FitLine (colors);

		for (int step = 0; step < REFINEMENT_STEPS; step++) {

			Bc7Line bestOfStep = new () { Error = float.PositiveInfinity };

			for (int lowBits = 0; lowBits < 4; lowBits++) {

				Bc7Line line = new () { StartLowBit = lowBits & 1, EndLowBit = lowBits >> 1 };

				if (mode == LowBits.None && lowBits > 0)
					break;
				if (mode == LowBits.PerLine && line.StartLowBit != line.EndLowBit)
					continue;

				for (int channel = 0; channel < 4; channel++) {
					line.Start[channel] = ReduceValue (start[channel], colorBits, additionalBits, line.StartLowBit);
					line.End[channel] = ReduceValue (end[channel], colorBits, additionalBits, line.EndLowBit);
				}

				for (int i = 0; i < weights.Length; i++)
					palette[i] = new Vector4 (
						GetValue (line, 0, weights[i]),
						GetValue (line, 1, weights[i]),
						GetValue (line, 2, weights[i]),
						hasAlpha ? GetValue (line, 3, weights[i]) : 255);

				for (int i = 0; i < colors.Length; i++) {

					float smallest = float.PositiveInfinity;

					for (int j = 0; j < palette.Length; j++) {
						float distance = Vector4.DistanceSquared (colors[i], palette[j]);
						if (distance < smallest) {
							smallest = distance;
							line.Indices[i] = (byte) j;
						}
					}

					line.Error += smallest;
				}

				if (line.Error < bestOfStep.Error)
					bestOfStep = line;
			}

			if (bestOfStep.Error >= best.Error)
				break;

			best = bestOfStep;

			for (int i = 0; i < colors.Length; i++)
				positions[i] = weights[best.Indices[i]] / 64f;

			if (best.Error == 0 || !TryImproveLine (colors, positions, out start, out end))
				break;
		}

		return best;

		byte GetValue (in Bc7Line line, int channel, int weight)
			=> BlockDecoder.Interpolate (
				BlockDecoder.ExpandBits (line.Start[channel] << additionalBits | line.StartLowBit, colorBits + additionalBits),
				BlockDecoder.ExpandBits (line.End[channel] << additionalBits | line.EndLowBit, colorBits + additionalBits),
				weight);
	}

	/// <returns>The value without the additional lowest bit, which is given.</returns>
	private static byte ReduceValue (float value, int bits, int additionalBits, int lowBit)
	{
		float scaled = value * ((1 << bits + additionalBits) - 1) / 255;
		return (byte) Math.Clamp ((int) MathF.Round ((scaled - lowBit) / (1 << additionalBits)), 0, (1 << bits) - 1);
	}

	/// <summary>
	/// The highest bit of the index of one pixel is not saved, so it must be 0. This can be achieved by reversing the line.
	/// </summary>
	private static unsafe void ReverseIfNecessary (ref Bc7Line line, int anchor, int indexBits)
	{
		int maximum = (1 << indexBits) - 1;

		if (line.Indices[anchor] <= maximum / 2)
			return;

		for (int i = 0; i < 4; i++)
			(line.Start[i], line.End[i]) = (line.End[i], line.Start[i]);

		(line.StartLowBit, line.EndLowBit) = (line.EndLowBit, line.StartLowBit);

		for (int i = 0; i < PIXELS_PER_BLOCK; i++)
			line.Indices[i] = (byte) (maximum - line.Indices[i]);
	}

	private static unsafe void WriteMode6 (Bc7Line line, Span<byte> block)
	{
		ReverseIfNecessary (ref line, 0, 4);

		BlockWriter writer = new ();
		writer.Write (1 << 6, 7);

		for (int channel = 0; channel < 4; channel++) {
			writer.Write (line.Start[channel], 7);
			writer.Write (line.End[channel], 7);
		}

		writer.Write (line.StartLowBit, 1);
		writer.Write (line.EndLowBit, 1);

		for (int i = 0; i < PIXELS_PER_BLOCK; i++)
			writer.Write (line.Indices[i], i == 0 ? 3 : 4);

		writer.CopyTo (block);
	}

	private static unsafe void WriteMode5 (Bc7Line color, Bc7Line alpha, Span<byte> block)
	{
		ReverseIfNecessary (ref color, 0, 2);
		ReverseIfNecessary (ref alpha, 0, 2);

		BlockWriter writer = new ();
		writer.Write (1 << 5, 6);
		writer.Write (0, 2); // The channels aren't exchanged.

		for (int channel = 0; channel < 3; channel++) {
			writer.Write (color.Start[channel], 7);
			writer.Write (color.End[channel], 7);
		}

		writer.Write (alpha.Start[3], 8);
		writer.Write (alpha.End[3], 8);

		for (int i = 0; i < PIXELS_PER_BLOCK; i++)
			writer.Write (color.Indices[i], i == 0 ? 1 : 2);

		for (int i = 0; i < PIXELS_PER_BLOCK; i++)
			writer.Write (alpha.Indices[i], i == 0 ? 1 : 2);

		writer.CopyTo (block);
	}

	private static unsafe void WriteMode1 (Bc7Line first, Bc7Line second, int partition, Span<byte> block)
	{
		// The position of the pixels within their subset
		Span<int> positions = stackalloc int[PIXELS_PER_BLOCK];
		int firstCount = 0, secondCount = 0;

		for (int i = 0; i < PIXELS_PER_BLOCK; i++) {
			bool isFirst = BlockDecoder.GetBc7Subset (2, partition, i) == 0;
			positions[i] = isFirst ? firstCount++ : secondCount++;

			if (!isFirst && BlockDecoder.IsBc7Anchor (2, partition, i))
				ReverseIfNecessary (ref second, positions[i], 3);
		}

		ReverseIfNecessary (ref first, 0, 3);

		BlockWriter writer = new ();
		writer.Write (1 << 1, 2);
		writer.Write (partition, 6);

		for (int channel = 0; channel < 3; channel++) {
			writer.Write (first.Start[channel], 6);
			writer.Write (first.End[channel], 6);
			writer.Write (second.Start[channel], 6);
			writer.Write (second.End[channel], 6);
		}

		writer.Write (first.StartLowBit, 1);
		writer.Write (second.StartLowBit, 1);

		for (int i = 0; i < PIXELS_PER_BLOCK; i++)
			writer.Write (
				BlockDecoder.GetBc7Subset (2, partition, i) == 0 ? first.Indices[positions[i]] : second.Indices[positions[i]],
				BlockDecoder.IsBc7Anchor (2, partition, i) ? 2 : 3);

		writer.CopyTo (block);
	}

	private struct BlockWriter
	{
		private UInt128 bits;
		private int position;

		public void Write (int value, int count)
		{
			bits |= (UInt128) (uint) value << position;
			position += count;
		}

		public readonly void CopyTo (Span<byte> block)
			=> BinaryPrimitives.WriteUInt128LittleEndian (block, bits);
	}

	#endregion
}
