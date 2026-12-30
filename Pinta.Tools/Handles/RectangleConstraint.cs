namespace Pinta.Tools;

public enum RectangleConstraintMode
{
	/// <summary>The rectangle can have any size.</summary>
	None,

	/// <summary>The relation of the width to the height is always the same.</summary>
	FixedRatio,

	/// <summary>The size is always the same. The whole rectangle is moved if a corner is dragged.</summary>
	FixedSize,
}

/// <summary>
/// Limits the size of a rectangle that is drawn by the user.
/// </summary>
/// <param name="Width">The width in pixels, or the first part of the ratio.</param>
/// <param name="Height">The height in pixels, or the second part of the ratio.</param>
public readonly record struct RectangleConstraint (RectangleConstraintMode Mode, double Width, double Height)
{
	public static RectangleConstraint None { get; } = new (RectangleConstraintMode.None, 0, 0);
	public static RectangleConstraint Square { get; } = new (RectangleConstraintMode.FixedRatio, 1, 1);
}
