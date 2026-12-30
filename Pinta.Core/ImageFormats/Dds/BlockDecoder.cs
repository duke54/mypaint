using System;
using System.Buffers.Binary;

namespace Pinta.Core;

/// <summary>
/// Reads blocks of 4x4 pixels with the compressed formats BC1 to BC5 and BC7.
/// They are described at https://learn.microsoft.com/windows/win32/direct3d11/texture-block-compression-in-direct3d-11
/// </summary>
internal static class BlockDecoder
{
	public const int PIXELS_PER_BLOCK = 16;

	#region BC1 to BC5

	/// <param name="hasFourColors">
	/// Whether the block always has four colors. Otherwise, one of them can be transparent, which depends on the order of the first two colors.
	/// </param>
	public static void DecodeColors (ReadOnlySpan<byte> block, Span<ColorBgra> pixels, bool hasFourColors)
	{
		ushort first = BinaryPrimitives.ReadUInt16LittleEndian (block);
		ushort second = BinaryPrimitives.ReadUInt16LittleEndian (block[2..]);
		uint indices = BinaryPrimitives.ReadUInt32LittleEndian (block[4..]);

		Span<ColorBgra> palette = stackalloc ColorBgra[4];
		CreateColorPalette (first, second, palette, hasFourColors || first > second);

		for (int i = 0; i < PIXELS_PER_BLOCK; i++)
			pixels[i] = palette[(int) (indices >> 2 * i & 3)];
	}

	public static void CreateColorPalette (ushort first, ushort second, Span<ColorBgra> palette, bool hasFourColors)
	{
		ColorBgra a = palette[0] = ExpandColor (first);
		ColorBgra b = palette[1] = ExpandColor (second);

		if (hasFourColors) {
			palette[2] = ColorBgra.FromBgr (Mix (a.B, b.B), Mix (a.G, b.G), Mix (a.R, b.R));
			palette[3] = ColorBgra.FromBgr (Mix (b.B, a.B), Mix (b.G, a.G), Mix (b.R, a.R));
		} else {
			palette[2] = ColorBgra.FromBgr ((byte) ((a.B + b.B) / 2), (byte) ((a.G + b.G) / 2), (byte) ((a.R + b.R) / 2));
			palette[3] = ColorBgra.Transparent;
		}

		static byte Mix (int near, int far)
			=> (byte) ((2 * near + far + 1) / 3);
	}

	/// <param name="color">5 bits red, 6 bits green, 5 bits blue</param>
	private static ColorBgra ExpandColor (ushort color)
	{
		int r = color >> 11;
		int g = color >> 5 & 63;
		int b = color & 31;
		return ColorBgra.FromBgr ((byte) (b << 3 | b >> 2), (byte) (g << 2 | g >> 4), (byte) (r << 3 | r >> 2));
	}

	/// <summary>
	/// Reads the alpha channel of BC2, which has 4 bits per pixel.
	/// </summary>
	public static void DecodeSmallAlpha (ReadOnlySpan<byte> block, Span<byte> values)
	{
		for (int i = 0; i < PIXELS_PER_BLOCK; i++)
			values[i] = (byte) ((block[i / 2] >> 4 * (i % 2) & 15) * 17);
	}

	/// <summary>
	/// Reads the alpha channel of BC3, or one of the channels of BC4 and BC5.
	/// </summary>
	public static void DecodeChannel (ReadOnlySpan<byte> block, Span<byte> values, bool isSigned)
	{
		Span<byte> palette = stackalloc byte[8];
		CreateChannelPalette (block[0], block[1], palette, isSigned);

		ulong indices = BinaryPrimitives.ReadUInt64LittleEndian (block) >> 16;
		for (int i = 0; i < PIXELS_PER_BLOCK; i++)
			values[i] = palette[(int) (indices >> 3 * i & 7)];
	}

	public static void CreateChannelPalette (byte first, byte second, Span<byte> palette, bool isSigned)
	{
		// Signed values from -127 to 127 are shown as values from 0 to 255.
		int a = isSigned ? Math.Max (-127, (int) (sbyte) first) + 127 : first;
		int b = isSigned ? Math.Max (-127, (int) (sbyte) second) + 127 : second;
		int maximum = isSigned ? 254 : 255;

		int steps = a > b ? 7 : 5;

		palette[0] = Scale (a);
		palette[1] = Scale (b);
		for (int i = 1; i < steps; i++)
			palette[i + 1] = Scale (((steps - i) * a + i * b) / (double) steps);

		if (steps == 5) {
			palette[6] = 0;
			palette[7] = 255;
		}

		byte Scale (double value)
			=> (byte) (value * 255 / maximum + 0.5);
	}

	#endregion

	#region BC7

	/// <param name="PartitionBits">The number of bits for the pattern that distributes the pixels to the subsets</param>
	/// <param name="ColorBits">The number of bits for each color channel of an endpoint</param>
	/// <param name="LowBits">The number of additional lowest bits: one for each endpoint, or for each subset, or none</param>
	private readonly record struct Bc7Mode (
		int Subsets,
		int PartitionBits,
		int RotationBits,
		int SelectionBits,
		int ColorBits,
		int AlphaBits,
		LowBits LowBits,
		int IndexBits,
		int SecondIndexBits);

	private enum LowBits
	{
		None,
		PerEndpoint,
		PerSubset,
	}

	private static readonly Bc7Mode[] bc7_modes = [
		new (3, 4, 0, 0, 4, 0, LowBits.PerEndpoint, 3, 0),
		new (2, 6, 0, 0, 6, 0, LowBits.PerSubset, 3, 0),
		new (3, 6, 0, 0, 5, 0, LowBits.None, 2, 0),
		new (2, 6, 0, 0, 7, 0, LowBits.PerEndpoint, 2, 0),
		new (1, 0, 2, 1, 5, 6, LowBits.None, 2, 3),
		new (1, 0, 2, 0, 7, 8, LowBits.None, 2, 2),
		new (1, 0, 0, 0, 7, 7, LowBits.PerEndpoint, 4, 0),
		new (2, 6, 0, 0, 5, 5, LowBits.PerEndpoint, 2, 0),
	];

	private static readonly byte[][] bc7_weights = [
		[0, 21, 43, 64],
		[0, 9, 18, 27, 37, 46, 55, 64],
		[0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64],
	];

	/// <summary>
	/// The position between the endpoints for each index, from 0 to 64.
	/// </summary>
	public static ReadOnlySpan<byte> GetBc7Weights (int indexBits)
		=> bc7_weights[indexBits - 2];

	// One bit per pixel
	private static readonly ushort[] two_subsets = [
		0xCCCC, 0x8888, 0xEEEE, 0xECC8, 0xC880, 0xFEEC, 0xFEC8, 0xEC80,
		0xC800, 0xFFEC, 0xFE80, 0xE800, 0xFFE8, 0xFF00, 0xFFF0, 0xF000,
		0xF710, 0x008E, 0x7100, 0x08CE, 0x008C, 0x7310, 0x3100, 0x8CCE,
		0x088C, 0x3110, 0x6666, 0x366C, 0x17E8, 0x0FF0, 0x718E, 0x399C,
		0xAAAA, 0xF0F0, 0x5A5A, 0x33CC, 0x3C3C, 0x55AA, 0x9696, 0xA55A,
		0x73CE, 0x13C8, 0x324C, 0x3BDC, 0x6996, 0xC33C, 0x9966, 0x0660,
		0x0272, 0x04E4, 0x4E40, 0x2720, 0xC936, 0x936C, 0x39C6, 0x639C,
		0x9336, 0x9CC6, 0x817E, 0xE718, 0xCCF0, 0x0FCC, 0x7744, 0xEE22,
	];

	// Two bits per pixel
	private static readonly uint[] three_subsets = [
		0xAA685050, 0x6A5A5040, 0x5A5A4200, 0x5450A0A8, 0xA5A50000, 0xA0A05050, 0x5555A0A0, 0x5A5A5050,
		0xAA550000, 0xAA555500, 0xAAAA5500, 0x90909090, 0x94949494, 0xA4A4A4A4, 0xA9A59450, 0x2A0A4250,
		0xA5945040, 0x0A425054, 0xA5A5A500, 0x55A0A0A0, 0xA8A85454, 0x6A6A4040, 0xA4A45000, 0x1A1A0500,
		0x0050A4A4, 0xAAA59090, 0x14696914, 0x69691400, 0xA08585A0, 0xAA821414, 0x50A4A450, 0x6A5A0200,
		0xA9A58000, 0x5090A0A8, 0xA8A09050, 0x24242424, 0x00AA5500, 0x24924924, 0x24499224, 0x50A50A50,
		0x500AA550, 0xAAAA4444, 0x66660000, 0xA5A0A5A0, 0x50A050A0, 0x69286928, 0x44AAAA44, 0x66666600,
		0xAA444444, 0x54A854A8, 0x95809580, 0x96969600, 0xA85454A8, 0x80959580, 0xAA141414, 0x96960000,
		0xAAAA1414, 0xA05050A0, 0xA0A5A5A0, 0x96000000, 0x40804080, 0xA9A8A9A8, 0xAAAAAA44, 0x2A4A5254,
	];

	// The index of one pixel per subset has one bit less. In the first subset, this is always the first pixel.

	private static ReadOnlySpan<byte> AnchorsOfTwo => [
		15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15,
		15, 2, 8, 2, 2, 8, 8, 15, 2, 8, 2, 2, 8, 8, 2, 2,
		15, 15, 6, 8, 2, 8, 15, 15, 2, 8, 2, 2, 2, 15, 15, 6,
		6, 2, 6, 8, 15, 15, 2, 2, 15, 15, 15, 15, 15, 2, 2, 15,
	];

	private static ReadOnlySpan<byte> SecondAnchorsOfThree => [
		3, 3, 15, 15, 8, 3, 15, 15, 8, 8, 6, 6, 6, 5, 3, 3,
		3, 3, 8, 15, 3, 3, 6, 10, 5, 8, 8, 6, 8, 5, 15, 15,
		8, 15, 3, 5, 6, 10, 8, 15, 15, 3, 15, 5, 15, 15, 15, 15,
		3, 15, 5, 5, 5, 8, 5, 10, 5, 10, 8, 13, 15, 12, 3, 3,
	];

	private static ReadOnlySpan<byte> ThirdAnchorsOfThree => [
		15, 8, 8, 3, 15, 15, 3, 8, 15, 15, 15, 15, 15, 15, 15, 8,
		15, 8, 15, 3, 15, 8, 15, 8, 3, 15, 6, 10, 15, 15, 10, 8,
		15, 3, 15, 10, 10, 8, 9, 10, 6, 15, 8, 15, 3, 6, 6, 8,
		15, 3, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 3, 15, 15, 8,
	];

	public static int GetBc7Subset (int subsets, int partition, int pixel)
		=> subsets switch {
			2 => two_subsets[partition] >> pixel & 1,
			3 => (int) (three_subsets[partition] >> 2 * pixel & 3),
			_ => 0,
		};

	public static bool IsBc7Anchor (int subsets, int partition, int pixel)
		=> pixel == 0
		|| subsets == 2 && pixel == AnchorsOfTwo[partition]
		|| subsets == 3 && (pixel == SecondAnchorsOfThree[partition] || pixel == ThirdAnchorsOfThree[partition]);

	public static void DecodeBc7 (ReadOnlySpan<byte> block, Span<ColorBgra> pixels)
	{
		if (block[0] == 0) {
			pixels[..PIXELS_PER_BLOCK].Clear (); // Not a valid block
			return;
		}

		int modeNumber = System.Numerics.BitOperations.TrailingZeroCount (block[0]);
		Bc7Mode mode = bc7_modes[modeNumber];

		UInt128 bits = BinaryPrimitives.ReadUInt128LittleEndian (block) >> modeNumber + 1;

		int partition = Read (ref bits, mode.PartitionBits);
		int rotation = Read (ref bits, mode.RotationBits);
		int selection = Read (ref bits, mode.SelectionBits);

		// The endpoints of all subsets: red, green, blue, alpha
		int endpoints = 2 * mode.Subsets;
		Span<int> values = stackalloc int[4 * 6];

		for (int channel = 0; channel < 4; channel++)
			for (int i = 0; i < endpoints; i++)
				values[channel * 6 + i] = Read (ref bits, channel < 3 ? mode.ColorBits : mode.AlphaBits);

		Span<int> lowBits = stackalloc int[6];
		for (int i = 0; i < endpoints; i++)
			lowBits[i] = mode.LowBits switch {
				LowBits.PerEndpoint => Read (ref bits, 1),
				LowBits.PerSubset => i % 2 == 0 ? Read (ref bits, 1) : lowBits[i - 1],
				_ => 0,
			};

		for (int channel = 0; channel < 4; channel++) {

			int length = channel < 3 ? mode.ColorBits : mode.AlphaBits;

			for (int i = 0; i < endpoints; i++) {
				ref int value = ref values[channel * 6 + i];

				value = length == 0
					? 255
					: mode.LowBits == LowBits.None
						? ExpandBits (value, length)
						: ExpandBits (value << 1 | lowBits[i], length + 1);
			}
		}

		Span<int> indices = stackalloc int[PIXELS_PER_BLOCK];
		Span<int> secondIndices = stackalloc int[PIXELS_PER_BLOCK];

		for (int i = 0; i < PIXELS_PER_BLOCK; i++)
			indices[i] = Read (ref bits, mode.IndexBits - (IsBc7Anchor (mode.Subsets, partition, i) ? 1 : 0));

		if (mode.SecondIndexBits > 0)
			for (int i = 0; i < PIXELS_PER_BLOCK; i++)
				secondIndices[i] = Read (ref bits, mode.SecondIndexBits - (i == 0 ? 1 : 0));

		Span<byte> color = stackalloc byte[4];

		for (int i = 0; i < PIXELS_PER_BLOCK; i++) {

			int start = 2 * GetBc7Subset (mode.Subsets, partition, i);

			int colorWeight = GetBc7Weights (mode.IndexBits)[indices[i]];
			int alphaWeight = colorWeight;

			if (mode.SecondIndexBits > 0) {
				alphaWeight = GetBc7Weights (mode.SecondIndexBits)[secondIndices[i]];
				if (selection == 1)
					(colorWeight, alphaWeight) = (alphaWeight, colorWeight);
			}

			for (int channel = 0; channel < 4; channel++)
				color[channel] = Interpolate (
					values[channel * 6 + start],
					values[channel * 6 + start + 1],
					channel < 3 ? colorWeight : alphaWeight);

			if (rotation > 0)
				(color[3], color[rotation - 1]) = (color[rotation - 1], color[3]);

			pixels[i] = ColorBgra.FromBgra (color[2], color[1], color[0], color[3]);
		}

		static int Read (ref UInt128 bits, int count)
		{
			int result = (int) (uint) (bits & (((UInt128) 1 << count) - 1));
			bits >>= count;
			return result;
		}
	}

	public static byte Interpolate (int first, int second, int weight)
		=> (byte) (((64 - weight) * first + weight * second + 32) >> 6);

	/// <summary>
	/// Fills the missing low bits with the highest bits, so that the largest value becomes 255.
	/// </summary>
	public static int ExpandBits (int value, int length)
	{
		value <<= 8 - length;
		return value | value >> length;
	}

	#endregion
}
