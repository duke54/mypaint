using System;

namespace Pinta.Core;

/// <summary>
/// Provides information about pens with pressure sensitivity.
/// </summary>
public static class PenInput
{
	private static bool is_available;

	/// <summary>
	/// A pen was detected for the first time.
	/// </summary>
	public static event EventHandler? BecameAvailable;

	/// <summary>
	/// Whether a pen is connected, or was used before.
	/// </summary>
	public static bool IsAvailable {
		get {
			if (!is_available && Gdk.Display.GetDefault ()?.GetDefaultSeat () is Gdk.Seat seat)
				is_available = seat.GetCapabilities ().HasFlag (Gdk.SeatCapabilities.TabletStylus);

			return is_available;
		}
	}

	/// <returns>The pressure from 0 to 1, or null if the event does not come from a pen.</returns>
	public static double? GetPressure (Gdk.Event? inputEvent)
	{
		// Touchscreens can also have a pressure, but it only depends on the size of the finger.
		if (inputEvent?.GetDevice ()?.Source != Gdk.InputSource.Pen)
			return null;

		if (!inputEvent.GetAxis (Gdk.AxisUse.Pressure, out double pressure))
			return null;

		if (!is_available) {
			is_available = true;
			BecameAvailable?.Invoke (null, EventArgs.Empty);
		}

		return Math.Clamp (pressure, 0, 1);
	}
}
