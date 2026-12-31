using System;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// Computes how a box is changed while the user drags one of its parts.
/// </summary>
/// <param name="Part">The part that is dragged.</param>
/// <param name="Box">The box at the beginning.</param>
/// <param name="Start">The position of the mouse pointer at the beginning.</param>
/// <param name="Pivot">The center of a rotation.</param>
internal readonly record struct BoxDrag (ShapeHandlePart Part, ShapeBox Box, PointD Start, PointD Pivot)
{
	/// <summary>
	/// The angle for a rotation while the Shift key is pressed.
	/// </summary>
	public const double ROTATION_STEP = Math.PI / 12;

	/// <param name="constrain">Whether to keep the aspect ratio, or to rotate in steps.</param>
	/// <param name="isCentered">Whether to keep the center in its place when the size is changed.</param>
	public ShapeBox MoveTo (PointD position, bool constrain, bool isCentered)
	{
		switch (Part.Action) {

			case ShapeHandleAction.Move:
				return Box with { Center = Box.Center + (position - Start).Rounded () };

			case ShapeHandleAction.Rotate:
				double angle = GetDirection (position, Pivot) - GetDirection (Start, Pivot);

				if (constrain)
					angle = Math.Round ((Box.Angle + angle) / ROTATION_STEP) * ROTATION_STEP - Box.Angle;

				return Box.Rotate (Pivot, angle);

			case ShapeHandleAction.Resize:
				double? aspectRatio =
					constrain && Box.Width != 0 && Box.Height != 0
					? Math.Abs (Box.Width / Box.Height)
					: null;

				return Box.Resize (
					Part.Horizontal,
					Part.Vertical,
					Box.Angle == 0 ? position.Rounded () : position,
					aspectRatio,
					isCentered);

			default:
				return Box;
		}
	}

	private static double GetDirection (PointD position, PointD center)
		=> Math.Atan2 (position.Y - center.Y, position.X - center.X);
}
