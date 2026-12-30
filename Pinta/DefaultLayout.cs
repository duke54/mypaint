using System;
using Pinta.Core;
using Pinta.Docking;

namespace Pinta;

/// <summary>
/// The original positions of the floating windows: the colors and the tools are on the left side,
/// and the layers and the history are on the right side.
/// </summary>
internal static class DefaultLayout
{
	private const int MARGIN = 5;
	private const int LAYERS_WIDTH = 232;
	private const int LAYERS_HEIGHT = 632;

	/// <summary>
	/// Small workspaces also need some space for the history below the layers.
	/// </summary>
	private const double MAXIMUM_LAYERS_HEIGHT = 0.7;

	private static readonly PointI large_colors_position = new (56, 40);
	private static readonly PointI large_tools_position = new (87, 392);

	private static bool IsLarge (Size workspace)
		=> workspace.Width >= 1600 && workspace.Height >= 700;

	/// <summary>
	/// Whether there is enough space for all controls of the Colors window. The size of the
	/// main window isn't known yet when it is created.
	/// </summary>
	public static bool IsLargeMonitor ()
	{
		Gio.ListModel monitors = Gdk.Display.GetDefault ()!.GetMonitors ();

		if (monitors.GetObject (0) is not Gdk.Monitor monitor)
			return false;

		monitor.GetGeometry (out Gdk.Rectangle geometry);
		return geometry.Width >= 1600 && geometry.Height >= 900;
	}

	public static WindowPlacement PlaceColors (Size workspace)
		=> PlaceLeft (IsLarge (workspace) ? large_colors_position : new PointI (MARGIN, MARGIN));

	/// <summary>
	/// Places the tools below the colors, or beside them if there is not enough space.
	/// </summary>
	public static WindowPlacement PlaceTools (Size workspace, FloatingWindow colors)
	{
		if (IsLarge (workspace))
			return PlaceLeft (large_tools_position);

		if (!colors.Visible)
			return PlaceLeft (new PointI (MARGIN, MARGIN));

		const int TOOLS_HEIGHT = 300;

		Size colorsSize = colors.GetNaturalSize ();
		int top = MARGIN + colorsSize.Height + MARGIN;

		return PlaceLeft (
			top + TOOLS_HEIGHT <= workspace.Height
			? new PointI (MARGIN, top)
			: new PointI (MARGIN + colorsSize.Width + MARGIN, MARGIN));
	}

	public static WindowPlacement PlaceLayers (Size workspace)
		=> new (
			IsRight: true,
			IsBottom: false,
			OffsetX: MARGIN,
			OffsetY: MARGIN,
			new Size (LAYERS_WIDTH, GetLayersHeight (workspace)));

	public static WindowPlacement PlaceHistory (Size workspace)
		=> new (
			IsRight: true,
			IsBottom: true,
			OffsetX: MARGIN,
			OffsetY: MARGIN,
			new Size (LAYERS_WIDTH, Math.Max (0, workspace.Height - GetLayersHeight (workspace) - 3 * MARGIN)));

	private static int GetLayersHeight (Size workspace)
		=> Math.Min (LAYERS_HEIGHT, (int) (workspace.Height * MAXIMUM_LAYERS_HEIGHT));

	private static WindowPlacement PlaceLeft (PointI position)
		=> new (
			IsRight: false,
			IsBottom: false,
			position.X,
			position.Y,
			Size.Empty);
}
