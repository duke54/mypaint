using System;
using Cairo;

namespace Pinta.Core;

/// <summary>
/// The toolbar item for choosing a single color or a pattern. It opens a window with all patterns.
/// </summary>
public sealed class FillPatternPicker : Gtk.MenuButton
{
	private const int COLUMNS = 9;
	private const int PREVIEW_SIZE = 32;

	private readonly Gtk.DrawingArea selected_preview;

	private HatchPattern? selected_pattern;

	public FillPatternPicker (HatchPattern? selectedPattern)
	{
		selected_pattern = selectedPattern;

		selected_preview = CreatePreview (() => SelectedPattern, 20);

		Gtk.Popover popover = Gtk.Popover.New ();
		Gtk.Grid grid = Gtk.Grid.New ();
		grid.SetAllMargins (6);

		for (int i = 0; i < HatchPatternExtensions.Choices.Length; i++) {

			HatchPattern? pattern = HatchPatternExtensions.Choices[i];

			Gtk.Button button = Gtk.Button.New ();
			button.AddCssClass (AdwaitaStyles.Flat);
			button.TooltipText = HatchPatternExtensions.GetLabel (pattern);
			button.SetChild (CreatePreview (() => pattern, PREVIEW_SIZE));
			button.OnClicked += (_, _) => {
				popover.Popdown ();
				SelectedPattern = pattern;
				ToolBarDropDownButton.FocusCanvas ();
			};

			grid.Attach (button, i % COLUMNS, i / COLUMNS, 1, 1);
		}

		popover.SetChild (grid);

		AlwaysShowArrow = true;
		SetChild (selected_preview);
		SetPopover (popover);

		UpdateTooltip ();
	}

	public event EventHandler? SelectedPatternChanged;

	/// <summary>
	/// The chosen pattern, or null for a single color
	/// </summary>
	public HatchPattern? SelectedPattern {
		get => selected_pattern;
		set {
			if (selected_pattern == value)
				return;

			selected_pattern = value;
			UpdateTooltip ();
			selected_preview.QueueDraw ();
			SelectedPatternChanged?.Invoke (this, EventArgs.Empty);
		}
	}

	private void UpdateTooltip ()
	{
		// Translators: {0} is the name of a pattern.
		TooltipText = Translations.GetString (
			"Fill: {0}\nA pattern uses the primary and the secondary color.",
			HatchPatternExtensions.GetLabel (selected_pattern));
	}

	private static Gtk.DrawingArea CreatePreview (Func<HatchPattern?> getPattern, int size)
	{
		Gtk.DrawingArea area = Gtk.DrawingArea.New ();
		area.ContentWidth = size;
		area.ContentHeight = size;
		area.Halign = Gtk.Align.Center;
		area.Valign = Gtk.Align.Center;

		area.SetDrawFunc ((_, g, width, height) => {
			area.GetStyleContext ().GetColor (out Gdk.RGBA textColor);
			Color color = new (textColor.Red, textColor.Green, textColor.Blue, textColor.Alpha);
			ToolFill fill = new (color, color with { A = 0.15 * color.A }, getPattern ());
			fill.SetAsSource (g);
			g.Paint ();
		});

		return area;
	}
}
