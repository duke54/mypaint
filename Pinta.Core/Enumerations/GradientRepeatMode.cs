namespace Pinta.Core;

/// <summary>
/// Determines the colors outside of the range between the start and the end of a gradient.
/// </summary>
public enum GradientRepeatMode
{
	/// <summary>
	/// The start color or the end color is used.
	/// </summary>
	None,

	/// <summary>
	/// The gradient starts again, so there is an edge between the end color and the start color.
	/// </summary>
	Wrapped,

	/// <summary>
	/// Every second repetition is mirrored, so there are no edges.
	/// </summary>
	Reflected,
}
