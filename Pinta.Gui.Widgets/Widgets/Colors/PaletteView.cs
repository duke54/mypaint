using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Gui.Widgets;

/// <summary>
/// Shows the colors of the current palette.
/// </summary>
internal sealed class PaletteView : Gtk.DrawingArea
{
	private const int COMPACT_ROWS = 2;

	private static readonly SwatchGrid grid = new (SwatchGrid.PALETTE_COLUMNS, SwatchSize: 12);

	private readonly IPaletteService palette;

	private bool shows_all_colors;
	private int highlighted_index = -1;

	/// <summary>
	/// The user has clicked a color with one of the mouse buttons.
	/// </summary>
	public event EventHandler<(int Index, uint Button)>? ColorClicked;

	public PaletteView (IPaletteService palette)
	{
		this.palette = palette;

		HasTooltip = true;
		TooltipText = Translations.GetString ("Left click to set the selected color. Right click to set the other color. Middle click to choose palette color.");
		Halign = Gtk.Align.Start;
		Valign = Gtk.Align.Start;

		SetDrawFunc ((_, context, _, _) => Draw (context));

		Gtk.GestureClick clickGesture = Gtk.GestureClick.New ();
		clickGesture.SetButton (0); // All mouse buttons
		clickGesture.OnPressed += (_, args) => {
			int index = grid.GetIndexAt (new PointD (args.X, args.Y), VisibleCount);
			if (index >= 0)
				ColorClicked?.Invoke (this, (index, clickGesture.GetCurrentButton ()));
		};
		AddController (clickGesture);

		Gtk.EventControllerMotion motionController = Gtk.EventControllerMotion.New ();
		motionController.OnMotion += (_, args) => SetHighlightedIndex (grid.GetIndexAt (new PointD (args.X, args.Y), VisibleCount));
		motionController.OnLeave += (_, _) => SetHighlightedIndex (-1);
		AddController (motionController);

		palette.CurrentPalette.PaletteChanged += (_, _) => UpdateSize ();

		UpdateSize ();
	}

	/// <summary>
	/// Whether the entire palette is shown, or only the first rows.
	/// </summary>
	public bool ShowsAllColors {
		get => shows_all_colors;
		set {
			shows_all_colors = value;
			UpdateSize ();
		}
	}

	private int VisibleCount
		=> shows_all_colors
			? palette.CurrentPalette.Colors.Count
			: Math.Min (palette.CurrentPalette.Colors.Count, COMPACT_ROWS * grid.Columns);

	private void UpdateSize ()
	{
		SetSizeRequest (
			grid.Columns * grid.SwatchSize,
			grid.GetRowCount (VisibleCount) * grid.SwatchSize);

		QueueDraw ();
	}

	private void SetHighlightedIndex (int index)
	{
		if (highlighted_index == index)
			return;

		highlighted_index = index;
		QueueDraw ();
	}

	private void Draw (Context g)
	{
		for (int i = 0; i < VisibleCount; i++)
			ColorDrawing.DrawSwatch (g, grid.GetBounds (i), palette.CurrentPalette.Colors[i]);

		if (highlighted_index < 0 || highlighted_index >= VisibleCount)
			return;

		RectangleD highlighted = grid.GetBounds (highlighted_index);
		g.DrawRectangle (highlighted.Inflated (-0.5, -0.5), new Color (0, 0, 0), 1);
		g.DrawRectangle (highlighted.Inflated (-1.5, -1.5), new Color (1, 1, 1), 1);
	}
}
