using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Gui.Widgets;

internal static class ColorDrawing
{
	private const int CHECKER_SIZE = 8;

	/// <summary>
	/// Draws a small circle that is visible on all colors.
	/// </summary>
	public static void DrawMarker (Context g, PointD center, double radius)
	{
		g.Save ();
		g.Arc (center.X, center.Y, radius, 0, 2 * Math.PI);
		g.SetSourceColor (new Color (0, 0, 0));
		g.LineWidth = 3;
		g.StrokePreserve ();
		g.SetSourceColor (new Color (1, 1, 1));
		g.LineWidth = 1.5;
		g.Stroke ();
		g.Restore ();
	}

	/// <summary>
	/// Draws a color on top of a pattern that is visible if the color is translucent.
	/// </summary>
	public static void DrawSwatch (Context g, RectangleD area, Color color)
	{
		if (color.A < 1)
			FillWithCheckers (g, area);

		g.FillRectangle (area, color);
	}

	public static void FillWithCheckers (Context g, RectangleD area)
	{
		using Pattern checkers = CairoExtensions.CreateTransparentBackgroundPattern (CHECKER_SIZE);
		g.FillRectangle (area, checkers, area.Location ());
	}
}
