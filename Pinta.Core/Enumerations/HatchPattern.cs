using System;
using System.Collections.Immutable;
using System.ComponentModel;

namespace Pinta.Core;

/// <summary>
/// The patterns with which tools can fill an area instead of a single color.
/// </summary>
/// <remarks>The settings file contains the values, so new patterns should be added at the end.</remarks>
public enum HatchPattern
{
	Horizontal,
	Vertical,
	ForwardDiagonal,
	BackwardDiagonal,
	Cross,
	DiagonalCross,
	Percent05,
	Percent10,
	Percent20,
	Percent25,
	Percent30,
	Percent40,
	Percent50,
	Percent60,
	Percent70,
	Percent75,
	Percent80,
	Percent90,
	LightDownwardDiagonal,
	LightUpwardDiagonal,
	DarkDownwardDiagonal,
	DarkUpwardDiagonal,
	WideDownwardDiagonal,
	WideUpwardDiagonal,
	LightVertical,
	LightHorizontal,
	NarrowVertical,
	NarrowHorizontal,
	DarkVertical,
	DarkHorizontal,
	DashedDownwardDiagonal,
	DashedUpwardDiagonal,
	DashedHorizontal,
	DashedVertical,
	SmallConfetti,
	LargeConfetti,
	ZigZag,
	Wave,
	DiagonalBrick,
	HorizontalBrick,
	Weave,
	Plaid,
	Divot,
	DottedGrid,
	DottedDiamond,
	Shingle,
	Trellis,
	Sphere,
	SmallGrid,
	SmallCheckerBoard,
	LargeCheckerBoard,
	OutlinedDiamond,
	SolidDiamond,
}

public static class HatchPatternExtensions
{
	/// <summary>
	/// The patterns are repeated after this number of pixels.
	/// </summary>
	internal const int SIZE = 8;

	/// <summary>
	/// The choices for the fill of a tool. A single color is represented by null.
	/// </summary>
	public static ImmutableArray<HatchPattern?> Choices { get; } = [null, .. ImmutableArray.CreateRange<HatchPattern, HatchPattern?> (ImmutableArray.Create (Enum.GetValues<HatchPattern> ()), pattern => pattern)];

	public static string GetLabel (HatchPattern? pattern)
		=> pattern switch {
			null => Translations.GetString ("Solid Color"),
			HatchPattern.Horizontal => Translations.GetString ("Horizontal"),
			HatchPattern.Vertical => Translations.GetString ("Vertical"),
			HatchPattern.ForwardDiagonal => Translations.GetString ("Forward Diagonal"),
			HatchPattern.BackwardDiagonal => Translations.GetString ("Backward Diagonal"),
			HatchPattern.Cross => Translations.GetString ("Cross"),
			HatchPattern.DiagonalCross => Translations.GetString ("Diagonal Cross"),
			HatchPattern.Percent05 => Translations.GetString ("5 Percent"),
			HatchPattern.Percent10 => Translations.GetString ("10 Percent"),
			HatchPattern.Percent20 => Translations.GetString ("20 Percent"),
			HatchPattern.Percent25 => Translations.GetString ("25 Percent"),
			HatchPattern.Percent30 => Translations.GetString ("30 Percent"),
			HatchPattern.Percent40 => Translations.GetString ("40 Percent"),
			HatchPattern.Percent50 => Translations.GetString ("50 Percent"),
			HatchPattern.Percent60 => Translations.GetString ("60 Percent"),
			HatchPattern.Percent70 => Translations.GetString ("70 Percent"),
			HatchPattern.Percent75 => Translations.GetString ("75 Percent"),
			HatchPattern.Percent80 => Translations.GetString ("80 Percent"),
			HatchPattern.Percent90 => Translations.GetString ("90 Percent"),
			HatchPattern.LightDownwardDiagonal => Translations.GetString ("Light Downward Diagonal"),
			HatchPattern.LightUpwardDiagonal => Translations.GetString ("Light Upward Diagonal"),
			HatchPattern.DarkDownwardDiagonal => Translations.GetString ("Dark Downward Diagonal"),
			HatchPattern.DarkUpwardDiagonal => Translations.GetString ("Dark Upward Diagonal"),
			HatchPattern.WideDownwardDiagonal => Translations.GetString ("Wide Downward Diagonal"),
			HatchPattern.WideUpwardDiagonal => Translations.GetString ("Wide Upward Diagonal"),
			HatchPattern.LightVertical => Translations.GetString ("Light Vertical"),
			HatchPattern.LightHorizontal => Translations.GetString ("Light Horizontal"),
			HatchPattern.NarrowVertical => Translations.GetString ("Narrow Vertical"),
			HatchPattern.NarrowHorizontal => Translations.GetString ("Narrow Horizontal"),
			HatchPattern.DarkVertical => Translations.GetString ("Dark Vertical"),
			HatchPattern.DarkHorizontal => Translations.GetString ("Dark Horizontal"),
			HatchPattern.DashedDownwardDiagonal => Translations.GetString ("Dashed Downward Diagonal"),
			HatchPattern.DashedUpwardDiagonal => Translations.GetString ("Dashed Upward Diagonal"),
			HatchPattern.DashedHorizontal => Translations.GetString ("Dashed Horizontal"),
			HatchPattern.DashedVertical => Translations.GetString ("Dashed Vertical"),
			HatchPattern.SmallConfetti => Translations.GetString ("Small Confetti"),
			HatchPattern.LargeConfetti => Translations.GetString ("Large Confetti"),
			HatchPattern.ZigZag => Translations.GetString ("Zigzag"),
			HatchPattern.Wave => Translations.GetString ("Wave"),
			HatchPattern.DiagonalBrick => Translations.GetString ("Diagonal Brick"),
			HatchPattern.HorizontalBrick => Translations.GetString ("Horizontal Brick"),
			HatchPattern.Weave => Translations.GetString ("Weave"),
			HatchPattern.Plaid => Translations.GetString ("Plaid"),
			HatchPattern.Divot => Translations.GetString ("Divot"),
			HatchPattern.DottedGrid => Translations.GetString ("Dotted Grid"),
			HatchPattern.DottedDiamond => Translations.GetString ("Dotted Diamond"),
			HatchPattern.Shingle => Translations.GetString ("Shingle"),
			HatchPattern.Trellis => Translations.GetString ("Trellis"),
			HatchPattern.Sphere => Translations.GetString ("Sphere"),
			HatchPattern.SmallGrid => Translations.GetString ("Small Grid"),
			HatchPattern.SmallCheckerBoard => Translations.GetString ("Small Checkerboard"),
			HatchPattern.LargeCheckerBoard => Translations.GetString ("Large Checkerboard"),
			HatchPattern.OutlinedDiamond => Translations.GetString ("Outlined Diamond"),
			HatchPattern.SolidDiamond => Translations.GetString ("Solid Diamond"),
			_ => throw new InvalidEnumArgumentException (nameof (pattern), (int) pattern, typeof (HatchPattern)),
		};

	/// <summary>
	/// Returns how much of a pixel has the first color of the pattern.
	/// </summary>
	/// <param name="x">A position from 0 to 7</param>
	/// <param name="y">A position from 0 to 7</param>
	/// <returns>A value from 0 (the second color) to 1 (the first color)</returns>
	internal static double GetCoverage (this HatchPattern pattern, int x, int y)
	{
		// The position between lines that go down and lines that go up, from the left to the right
		int down = (x - y + SIZE) % SIZE;
		int up = (x + y + 1) % SIZE;

		return pattern switch {
			HatchPattern.Horizontal => Draw (y == 0),
			HatchPattern.Vertical => Draw (x == 0),
			HatchPattern.ForwardDiagonal => DrawSmoothLine (down),
			HatchPattern.BackwardDiagonal => DrawSmoothLine (up),
			HatchPattern.Cross => Draw (x == 0 || y == 0),
			HatchPattern.DiagonalCross => Math.Max (DrawSmoothLine (down), DrawSmoothLine (up)),

			HatchPattern.Percent05 => DrawDots (4),
			HatchPattern.Percent10 => DrawDots (8),
			HatchPattern.Percent20 => DrawDots (12),
			HatchPattern.Percent25 => DrawDots (16),
			HatchPattern.Percent30 => DrawDots (20),
			HatchPattern.Percent40 => DrawDots (24),
			HatchPattern.Percent50 => DrawDots (32),
			HatchPattern.Percent60 => DrawDots (40),
			HatchPattern.Percent70 => DrawDots (44),
			HatchPattern.Percent75 => DrawDots (48),
			HatchPattern.Percent80 => DrawDots (52),
			HatchPattern.Percent90 => DrawDots (56),

			HatchPattern.LightDownwardDiagonal => Draw (down % 4 == 0),
			HatchPattern.LightUpwardDiagonal => Draw (up % 4 == 0),
			HatchPattern.DarkDownwardDiagonal => Draw (down % 4 < 2),
			HatchPattern.DarkUpwardDiagonal => Draw (up % 4 < 2),
			HatchPattern.WideDownwardDiagonal => Draw (down < 3),
			HatchPattern.WideUpwardDiagonal => Draw (up < 3),
			HatchPattern.LightVertical => Draw (x % 4 == 0),
			HatchPattern.LightHorizontal => Draw (y % 4 == 0),
			HatchPattern.NarrowVertical => Draw (x % 2 == 0),
			HatchPattern.NarrowHorizontal => Draw (y % 2 == 0),
			HatchPattern.DarkVertical => Draw (x % 4 < 2),
			HatchPattern.DarkHorizontal => Draw (y % 4 < 2),
			HatchPattern.DashedDownwardDiagonal => Draw (down % 4 == 0 && y < 4),
			HatchPattern.DashedUpwardDiagonal => Draw (up % 4 == 0 && y < 4),
			HatchPattern.DashedHorizontal => Draw (y == 0 && x < 4 || y == 4 && x >= 4),
			HatchPattern.DashedVertical => Draw (x == 0 && y < 4 || x == 4 && y >= 4),

			HatchPattern.SmallConfetti => DrawBitmap (0x80, 0x08, 0x40, 0x02, 0x10, 0x01, 0x20, 0x04),
			HatchPattern.LargeConfetti => DrawBitmap (0xC0, 0xCC, 0x8D, 0x81, 0x30, 0x33, 0x03, 0x00),
			HatchPattern.ZigZag => Draw (y % 4 == Math.Min (x, SIZE - 1 - x)),
			HatchPattern.Wave => DrawBitmap (0x60, 0x99, 0x06, 0x00, 0x60, 0x99, 0x06, 0x00),
			HatchPattern.DiagonalBrick => DrawBitmap (0x01, 0x02, 0x04, 0x08, 0x18, 0x24, 0x42, 0x81),
			HatchPattern.HorizontalBrick => Draw (y % 4 == 0 || x == (y < 4 ? 0 : 4)),
			HatchPattern.Weave => Draw (down % 4 == 0 && up is >= 1 and <= 4 || up % 4 == 0 && down is >= 5 or 0),
			HatchPattern.Plaid => Draw (y < 4 ? (x + y) % 2 == 0 : x < 4),
			HatchPattern.Divot => DrawBitmap (0x00, 0x10, 0x08, 0x10, 0x00, 0x80, 0x01, 0x80),
			HatchPattern.DottedGrid => Draw (x == 0 && y % 2 == 0 || y == 0 && x % 2 == 0),
			HatchPattern.DottedDiamond => Draw ((down == 0 || (x + y) % SIZE == 0) && x % 2 == 0),
			HatchPattern.Shingle => DrawBitmap (0x03, 0x84, 0x48, 0x30, 0x08, 0x04, 0x02, 0x01),
			HatchPattern.Trellis => Draw (y % 2 == 0 || x % 4 / 2 == (x + y / 2) % 2),
			HatchPattern.Sphere => DrawBitmap (0x60, 0xB0, 0xF0, 0x60, 0x06, 0x0B, 0x0F, 0x06),
			HatchPattern.SmallGrid => Draw (x % 4 == 0 || y % 4 == 0),
			HatchPattern.SmallCheckerBoard => Draw ((x / 2 + y / 2) % 2 == 0),
			HatchPattern.LargeCheckerBoard => Draw ((x / 4 + y / 4) % 2 == 0),
			HatchPattern.OutlinedDiamond => Draw (down == 0 || (x + y) % SIZE == 0),
			HatchPattern.SolidDiamond => Draw (Math.Abs (x - 3) + Math.Abs (y - 3) <= 3),

			_ => throw new InvalidEnumArgumentException (nameof (pattern), (int) pattern, typeof (HatchPattern)),
		};

		static double Draw (bool isFirstColor)
			=> isFirstColor ? 1 : 0;

		// A diagonal line without visible steps
		static double DrawSmoothLine (int position)
			=> position switch {
				0 => 1,
				1 or SIZE - 1 => 0.3,
				_ => 0,
			};

		// Evenly distributes a number of pixels in the square, which has 64 pixels.
		double DrawDots (int count)
		{
			int rank = 0;
			for (int bit = 1; bit < SIZE; bit *= 2) {
				int right = (x & bit) != 0 ? 1 : 0;
				int bottom = (y & bit) != 0 ? 1 : 0;
				rank = 4 * rank + 2 * (right ^ bottom) + bottom;
			}
			return Draw (rank < count);
		}

		// Each byte is a row, and its highest bit is on the left side.
		double DrawBitmap (params ReadOnlySpan<byte> rows)
			=> Draw ((rows[y] >> (SIZE - 1 - x) & 1) == 1);
	}
}
