using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Gui.Widgets;

/// <summary>
/// Shows the primary and the secondary color, and lets the user choose which of them is edited.
/// </summary>
internal sealed class ColorTargetSelector : Gtk.DrawingArea
{
	private static readonly RectangleD primary_area = new (3, 3, 32, 32);
	private static readonly RectangleD secondary_area = new (21, 21, 32, 32);

	private readonly IPaletteService palette;

	private bool is_primary = true;

	public event EventHandler? TargetChanged;

	public ColorTargetSelector (IPaletteService palette)
	{
		this.palette = palette;

		WidthRequest = 56;
		HeightRequest = 56;
		Halign = Gtk.Align.Start;
		TooltipText = Translations.GetString ("Click a color to edit it in this panel.");

		SetDrawFunc ((_, context, _, _) => Draw (context));

		Gtk.GestureClick gesture = Gtk.GestureClick.New ();
		gesture.OnPressed += (_, args) => {
			PointD position = new (args.X, args.Y);

			// The primary color is in front of the secondary color.
			if (primary_area.ContainsPoint (position))
				IsPrimary = true;
			else if (secondary_area.ContainsPoint (position))
				IsPrimary = false;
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

	private void Draw (Context g)
	{
		DrawColor (g, secondary_area, palette.SecondaryColor, !is_primary);
		DrawColor (g, primary_area, palette.PrimaryColor, is_primary);
	}

	private void DrawColor (Context g, RectangleD area, Color color, bool isSelected)
	{
		ColorDrawing.DrawSwatch (g, area, color);

		g.DrawRectangle (area, new Color (0, 0, 0), 1);
		g.DrawRectangle (area.Inflated (-1, -1), new Color (1, 1, 1), 1);

		if (!isSelected)
			return;

		GetStyleContext ().GetColor (out Gdk.RGBA foreground);
		g.DrawRectangle (area.Inflated (2, 2), foreground.ToCairoColor (), 2);
	}
}
