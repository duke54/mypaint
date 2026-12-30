using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Gui.Widgets;

/// <summary>
/// Shows the primary and the secondary color, and lets the user choose which of them is edited.
/// It also contains the symbols to swap and to reset the colors.
/// </summary>
internal sealed class ColorTargetSelector : Gtk.DrawingArea
{
	private static readonly RectangleD primary_area = new (1, 1, 33, 33);
	private static readonly RectangleD secondary_area = new (19, 19, 33, 33);
	private static readonly RectangleD swap_area = new (38, 0, 17, 17);
	private static readonly RectangleD reset_area = new (0, 38, 17, 17);

	private readonly IPaletteService palette;

	private bool is_primary = true;

	public event EventHandler? TargetChanged;
	public event EventHandler? SwapClicked;
	public event EventHandler? ResetClicked;

	/// <summary>
	/// The user has double-clicked one of the colors to edit it in a larger dialog.
	/// </summary>
	public event EventHandler? DialogRequested;

	public ColorTargetSelector (IPaletteService palette)
	{
		this.palette = palette;

		WidthRequest = 56;
		HeightRequest = 56;
		Halign = Gtk.Align.Start;
		Valign = Gtk.Align.Start;

		HasTooltip = true;
		OnQueryTooltip += (_, args) => {
			string? text = GetTooltip (new PointD (args.X, args.Y));
			args.Tooltip.SetText (text);
			return text is not null;
		};

		SetDrawFunc ((_, context, _, _) => Draw (context));

		Gtk.GestureClick gesture = Gtk.GestureClick.New ();
		gesture.OnPressed += (_, args) => {
			PointD position = new (args.X, args.Y);

			if (swap_area.ContainsPoint (position)) {
				SwapClicked?.Invoke (this, EventArgs.Empty);
				return;
			}

			if (reset_area.ContainsPoint (position)) {
				ResetClicked?.Invoke (this, EventArgs.Empty);
				return;
			}

			// The primary color is in front of the secondary color.
			if (primary_area.ContainsPoint (position))
				IsPrimary = true;
			else if (secondary_area.ContainsPoint (position))
				IsPrimary = false;
			else
				return;

			if (args.NPress == 2)
				DialogRequested?.Invoke (this, EventArgs.Empty);
		};
		AddController (gesture);
	}

	/// <summary>
	/// Whether the primary color is edited.
	/// </summary>
	public bool IsPrimary {
		get => is_primary;
		set {
			if (is_primary == value)
				return;

			is_primary = value;
			QueueDraw ();
			TargetChanged?.Invoke (this, EventArgs.Empty);
		}
	}

	private static string? GetTooltip (PointD position)
	{
		string shortcutLabel = Translations.GetString ("Shortcut key");

		if (swap_area.ContainsPoint (position))
			return $"{Translations.GetString ("Click to switch between primary and secondary color.")}\n{shortcutLabel}: X";

		if (reset_area.ContainsPoint (position))
			return Translations.GetString ("Click to reset primary and secondary color.");

		if (primary_area.ContainsPoint (position))
			return $"{Translations.GetString ("Primary color")}\n{shortcutLabel}: C";

		if (secondary_area.ContainsPoint (position))
			return $"{Translations.GetString ("Secondary color")}\n{shortcutLabel}: C";

		return null;
	}

	private void Draw (Context g)
	{
		DrawColor (g, secondary_area, palette.SecondaryColor, !is_primary);
		DrawColor (g, primary_area, palette.PrimaryColor, is_primary);
		DrawSwapSymbol (g);
		DrawResetSymbol (g);
	}

	private static void DrawColor (Context g, RectangleD area, Color color, bool isSelected)
	{
		ColorDrawing.DrawSwatch (g, area, color);

		g.DrawRectangle (area.Inflated (-0.5, -0.5), new Color (0, 0, 0), 1);
		g.DrawRectangle (area.Inflated (-1.5, -1.5), new Color (1, 1, 1), 1);

		if (!isSelected)
			return;

		// A triangle marks the color that is edited.
		const double SIZE = 7;
		double center = area.X + area.Width / 2;
		double bottom = area.Y + area.Height - 1.5;

		g.MoveTo (center - SIZE, bottom);
		g.LineTo (center, bottom - SIZE);
		g.LineTo (center + SIZE, bottom);
		g.ClosePath ();
		g.SetSourceColor (new Color (1, 1, 1));
		g.FillPreserve ();
		g.SetSourceColor (new Color (0, 0, 0));
		g.LineWidth = 1;
		g.Stroke ();
	}

	/// <summary>
	/// Draws an arc with an arrow head at both ends.
	/// </summary>
	private static void DrawSwapSymbol (Context g)
	{
		const double HEAD = 3.5;

		PointD start = new (swap_area.X + 3, swap_area.Y + 5);
		PointD end = new (swap_area.X + 11.5, swap_area.Y + 14);

		g.SetSourceColor (new Color (0.27, 0.53, 0.8));
		g.LineWidth = 2;

		g.MoveTo (start.X, start.Y);
		g.CurveTo (start.X + 6, start.Y, end.X, end.Y - 7, end.X, end.Y);

		g.MoveTo (start.X + HEAD, start.Y - HEAD);
		g.LineTo (start.X, start.Y);
		g.LineTo (start.X + HEAD, start.Y + HEAD);

		g.MoveTo (end.X - HEAD, end.Y - HEAD);
		g.LineTo (end.X, end.Y);
		g.LineTo (end.X + HEAD, end.Y - HEAD);

		g.Stroke ();
	}

	private static void DrawResetSymbol (Context g)
	{
		const double SIZE = 9;

		Color gray = new (0.5, 0.5, 0.5);

		RectangleD white = new (reset_area.X + 5.5, reset_area.Y + 5.5, SIZE, SIZE);
		g.FillRectangle (white, new Color (1, 1, 1));
		g.DrawRectangle (white, gray, 1);

		RectangleD black = new (reset_area.X + 1.5, reset_area.Y + 1.5, SIZE, SIZE);
		g.FillRectangle (black, new Color (0, 0, 0));
		g.DrawRectangle (black, gray, 1);
	}
}
