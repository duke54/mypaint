using System;

namespace Pinta.Core;

/// <summary>
/// An area with four corners. The positions are fractions of the width and the height of an image.
/// </summary>
public readonly record struct Quadrilateral (
	PointD TopLeft,
	PointD TopRight,
	PointD BottomRight,
	PointD BottomLeft)
{
	/// <summary>
	/// The whole image.
	/// </summary>
	public static Quadrilateral Full { get; } = new (new (0, 0), new (1, 0), new (1, 1), new (0, 1));

	public const int CORNER_COUNT = 4;

	/// <param name="index">The corners are in clockwise order. The first one is the top left corner.</param>
	public PointD GetCorner (int index)
		=> index switch {
			0 => TopLeft,
			1 => TopRight,
			2 => BottomRight,
			3 => BottomLeft,
			_ => throw new ArgumentOutOfRangeException (nameof (index)),
		};

	/// <returns>A copy in which one corner is moved.</returns>
	public Quadrilateral WithCorner (int index, PointD position)
		=> index switch {
			0 => this with { TopLeft = position },
			1 => this with { TopRight = position },
			2 => this with { BottomRight = position },
			3 => this with { BottomLeft = position },
			_ => throw new ArgumentOutOfRangeException (nameof (index)),
		};
}
