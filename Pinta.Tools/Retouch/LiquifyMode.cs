namespace Pinta.Tools;

internal enum LiquifyMode
{
	/// <summary>Moves the image together with the mouse pointer</summary>
	Push,
	Grow,
	Shrink,
	TwistClockwise,
	TwistCounterclockwise,
	/// <summary>Moves the image back to where it was</summary>
	Restore,
}
