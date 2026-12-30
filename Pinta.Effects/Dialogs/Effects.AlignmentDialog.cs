using System;
using System.Collections.Generic;
using Pinta.Core;

namespace Pinta.Effects;

public sealed class AlignmentDialog : Gtk.Dialog
{
	private const int SPACING = 6;

	private readonly Dictionary<AlignPosition, Gtk.ToggleButton> buttons = [];

	public AlignPosition SelectedPosition { get; private set; }

	public event EventHandler? PositionChanged;

	public AlignmentDialog (IChromeService chrome)
	{
		// --- Control creation

		Gtk.Widget both = CreateGroup (
			Translations.GetString ("Horizontal and Vertical"),
			[
				CreateIconButton (Translations.GetString ("Top Left"), Resources.Icons.ResizeCanvasNW, AlignPosition.TopLeft),
				CreateIconButton (Translations.GetString ("Top Center"), Resources.Icons.ResizeCanvasUp, AlignPosition.TopCenter),
				CreateIconButton (Translations.GetString ("Top Right"), Resources.Icons.ResizeCanvasNE, AlignPosition.TopRight),
				CreateIconButton (Translations.GetString ("Center Left"), Resources.Icons.ResizeCanvasLeft, AlignPosition.CenterLeft),
				CreateIconButton (Translations.GetString ("Center"), Resources.Icons.ResizeCanvasBase, AlignPosition.Center),
				CreateIconButton (Translations.GetString ("Center Right"), Resources.Icons.ResizeCanvasRight, AlignPosition.CenterRight),
				CreateIconButton (Translations.GetString ("Bottom Left"), Resources.Icons.ResizeCanvasSW, AlignPosition.BottomLeft),
				CreateIconButton (Translations.GetString ("Bottom Center"), Resources.Icons.ResizeCanvasDown, AlignPosition.BottomCenter),
				CreateIconButton (Translations.GetString ("Bottom Right"), Resources.Icons.ResizeCanvasSE, AlignPosition.BottomRight),
			]);

		Gtk.Widget horizontal = CreateGroup (
			Translations.GetString ("Only Horizontal"),
			[
				CreateIconButton (Translations.GetString ("Left"), Resources.Icons.AlignHorizontalLeft, AlignPosition.Left),
				CreateIconButton (Translations.GetString ("Center"), Resources.Icons.AlignHorizontalCenter, AlignPosition.HorizontalCenter),
				CreateIconButton (Translations.GetString ("Right"), Resources.Icons.AlignHorizontalRight, AlignPosition.Right),
			]);

		Gtk.Widget vertical = CreateGroup (
			Translations.GetString ("Only Vertical"),
			[
				CreateIconButton (Translations.GetString ("Top"), Resources.Icons.AlignVerticalTop, AlignPosition.Top),
				CreateIconButton (Translations.GetString ("Center"), Resources.Icons.AlignVerticalCenter, AlignPosition.VerticalCenter),
				CreateIconButton (Translations.GetString ("Bottom"), Resources.Icons.AlignVerticalBottom, AlignPosition.Bottom),
			]);

		// --- Initialization (Gtk.Window)

		Title = Translations.GetString ("Align Object");
		TransientFor = chrome.MainWindow;
		Modal = true;
		Resizable = false;

		// --- Initialization (Gtk.Dialog)

		Gtk.Box content_area = this.GetContentAreaBox ();
		content_area.SetAllMargins (12);
		content_area.Spacing = 3 * SPACING;
		content_area.Append (both);
		content_area.Append (horizontal);
		content_area.Append (vertical);

		this.AddCancelOkButtons ();
		this.SetDefaultResponse (Gtk.ResponseType.Ok);

		// --- Initialization (AlignmentDialog)

		SetSelectedPosition (AlignPosition.Center); // Set the default selection

		// --- Initial behavior execution

		Show ();

		// Otherwise the Enter key chooses the first position instead of closing the dialog.
		GetWidgetForResponse ((int) Gtk.ResponseType.Ok)!.GrabFocus ();
	}

	/// <summary>
	/// Arranges the buttons in rows of three below a header.
	/// </summary>
	private static Gtk.Widget CreateGroup (string header, IReadOnlyList<Gtk.ToggleButton> groupButtons)
	{
		const int COLUMNS = 3;

		Gtk.Label label = Gtk.Label.New (header);
		label.AddCssClass (AdwaitaStyles.Heading);
		label.Halign = Gtk.Align.Start;

		Gtk.Grid grid = new () {
			RowSpacing = SPACING,
			ColumnSpacing = SPACING,
			RowHomogeneous = true,
			ColumnHomogeneous = true,
		};
		for (int i = 0; i < groupButtons.Count; i++)
			grid.Attach (groupButtons[i], i % COLUMNS, i / COLUMNS, 1, 1);

		Gtk.Box result = Gtk.Box.New (Gtk.Orientation.Vertical, SPACING);
		result.Append (label);
		result.Append (grid);
		return result;
	}

	private Gtk.ToggleButton CreateIconButton (
		string tooltip,
		string iconName,
		AlignPosition position)
	{
		Gtk.ToggleButton button = new () {
			TooltipText = tooltip,
			Hexpand = true,
		};

		button.SetIconName (iconName);

		button.OnClicked += (_, _) => {
			SetSelectedPosition (position);
			PositionChanged?.Invoke (this, EventArgs.Empty);
		};

		buttons.Add (position, button);

		return button;
	}

	private void SetSelectedPosition (AlignPosition position)
	{
		SelectedPosition = position;

		foreach (var (buttonPosition, button) in buttons)
			button.SetActive (buttonPosition == position);
	}
}
