using System;
using System.Collections.Generic;
using System.Linq;
using Pinta.Core;
using Pinta.Resources;

namespace Pinta.Gui.Widgets;

/// <summary>
/// The content of the status bar: a help text or the selection on the left side,
/// and the size of the image, the position of the mouse pointer and the zoom on the right side.
/// </summary>
public sealed class StatusBarWidget : Gtk.Box
{
	private readonly ChromeManager chrome;
	private readonly WorkspaceManager workspace;
	private readonly ViewActions view;

	private readonly Gtk.Label status_label;
	private readonly Gtk.Label size_label;
	private readonly Gtk.Label cursor_label;
	private readonly Gtk.MenuButton metric_button;
	private readonly Gtk.Button quick_size_button;
	private readonly Gtk.Scale zoom_slider;

	private string tool_text = string.Empty;
	private bool is_updating_slider;

	public StatusBarWidget (ChromeManager chrome, WorkspaceManager workspace, ViewActions view)
	{
		this.chrome = chrome;
		this.workspace = workspace;
		this.view = view;

		status_label = Gtk.Label.New (null);
		status_label.Xalign = 0;
		status_label.Hexpand = true;
		status_label.Ellipsize = Pango.EllipsizeMode.End;

		size_label = CreateNumberLabel (Translations.GetString ("Size of the image"));
		cursor_label = CreateNumberLabel (Translations.GetString ("Position of the mouse pointer"));

		metric_button = new Gtk.MenuButton {
			MenuModel = view.CreateMetricMenu (),
			TooltipText = Translations.GetString ("Units"),
			CanFocus = false,
			Direction = Gtk.ArrowType.Up,
		};

		quick_size_button = Gtk.Button.NewFromIconName (Icons.ViewZoomWindow);
		quick_size_button.CanFocus = false;
		quick_size_button.OnClicked += (_, _) => ToggleQuickSize ();

		zoom_slider = Gtk.Scale.NewWithRange (Gtk.Orientation.Horizontal, -1, 1, 0.05);
		zoom_slider.WidthRequest = 120;
		zoom_slider.DrawValue = false;
		zoom_slider.CanFocus = false;
		zoom_slider.TooltipText = Translations.GetString ("Zoom");
		zoom_slider.OnValueChanged += (_, _) => ApplySlider ();

		// --- Initialization (Gtk.Widget)

		AddCssClass (Styles.StatusBar);

		// --- Initialization (Gtk.Box)

		SetOrientation (Gtk.Orientation.Horizontal);
		Append (status_label);
		Append (GtkExtensions.CreateToolBarSeparator ());
		Append (Gtk.Image.NewFromIconName (Icons.ImageSize));
		Append (size_label);
		Append (GtkExtensions.CreateToolBarSeparator ());
		Append (Gtk.Image.NewFromIconName (Icons.CursorPosition));
		Append (cursor_label);
		Append (GtkExtensions.CreateToolBarSeparator ());
		Append (metric_button);
		Append (GtkExtensions.CreateToolBarSeparator ());
		Append (view.ZoomComboBox);
		Append (quick_size_button);
		Append (view.ZoomOut.CreateToolBarItem ());
		Append (zoom_slider);
		Append (view.ZoomIn.CreateToolBarItem ());

		// --- Event handlers

		chrome.StatusBarTextChanged += (_, args) => {
			tool_text = args.Text.Trim ();
			UpdateStatus ();
		};

		chrome.LastCanvasCursorPointChanged += (_, _) => UpdateCursorPosition ();

		view.RulerMetricChanged += (_, _) => UpdateAll ();

		workspace.SelectionChanged += (_, _) => UpdateStatus ();
		workspace.ActiveDocumentChanged += (_, _) => UpdateAll ();
		workspace.DocumentClosed += (_, _) => UpdateAll ();
		workspace.DocumentActivated += (_, args) => {

			Document document = args.Document;

			void HandleChange (object? sender, EventArgs e)
			{
				if (workspace.HasOpenDocuments && workspace.ActiveDocument == document)
					UpdateAll ();
			}

			document.Workspace.ViewSizeChanged += HandleChange;
			document.ResolutionChanged += HandleChange;
			document.History.HistoryItemAdded += HandleChange;
			document.History.ActionUndone += HandleChange;
			document.History.ActionRedone += HandleChange;
		};

		UpdateAll ();
	}

	/// <summary>
	/// Creates a label that doesn't change its width for common numbers.
	/// </summary>
	private static Gtk.Label CreateNumberLabel (string tooltip)
	{
		Gtk.Label result = Gtk.Label.New (null);
		result.Xalign = 0;
		result.WidthChars = 11;
		result.TooltipText = tooltip;
		return result;
	}

	private MetricType Metric
		=> (MetricType) (view.RulerMetric.GetState ()?.GetInt32 () ?? 0);

	private static LengthUnit? GetUnit (MetricType metric) => metric switch {
		MetricType.Inches => LengthUnit.Inch,
		MetricType.Centimeters => LengthUnit.Centimeter,
		_ => null, // Pixels
	};

	private static string GetSymbol (MetricType metric) => metric switch {
		MetricType.Inches => Translations.GetString ("in"),
		MetricType.Centimeters => Translations.GetString ("cm"),
		_ => Translations.GetString ("px"),
	};

	/// <summary>
	/// Formats lengths in the current unit.
	/// </summary>
	private string Format (string separator, params IEnumerable<double> lengths)
	{
		LengthUnit? unit = GetUnit (Metric);
		ImageResolution resolution = workspace.ActiveDocument.Resolution;
		return string.Join (separator, lengths.Select (length => resolution.FormatLength (length, unit)));
	}

	private void UpdateAll ()
	{
		metric_button.Label = GetSymbol (Metric);

		UpdateStatus ();
		UpdateCursorPosition ();
		UpdateZoom ();

		size_label.SetText (
			workspace.HasOpenDocuments
			? Format (" × ", workspace.ImageSize.Width, workspace.ImageSize.Height)
			: string.Empty);
	}

	private void UpdateCursorPosition ()
	{
		cursor_label.SetText (
			workspace.HasOpenDocuments
			? Format (", ", chrome.LastCanvasCursorPoint.X, chrome.LastCanvasCursorPoint.Y)
			: string.Empty);
	}

	/// <summary>
	/// Shows the position and size of the selection. Without a selection, the help text of the tool is shown.
	/// </summary>
	private void UpdateStatus ()
	{
		if (!workspace.HasOpenDocuments || !workspace.ActiveDocument.Selection.Visible) {
			SetStatusText (tool_text);
			return;
		}

		DocumentSelection selection = workspace.ActiveDocument.Selection;
		RectangleI bounds = selection.GetPixelBounds ();
		string symbol = GetSymbol (Metric);

		// Translators: {0} is a position such as "10, 20", {1} is a size such as "300 × 200", and {2} is a unit such as "px".
		string text = Translations.GetString (
			"Selection top left: {0} {2}. Bounding rectangle size: {1} {2}.",
			Format (", ", bounds.X, bounds.Y),
			Format (" × ", bounds.Width, bounds.Height),
			symbol);

		// The angle is only known while the selection is changed with the move tools.
		if (selection.TransformBox is ShapeBox box && GetDegrees (box.Angle) is double angle && angle != 0)
			text += " " + Translations.GetString ("Angle: {0}°.", angle.ToString ("0.00"));

		SetStatusText (text);
	}

	/// <summary>
	/// Converts an angle to the number of degrees that is displayed.
	/// </summary>
	private static double GetDegrees (double radians)
		=> Math.Round (radians * 180 / Math.PI, 2);

	private void SetStatusText (string text)
	{
		// The help text of some tools has several lines.
		string singleLine = string.Join (" ", text.Split ('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

		status_label.SetText (singleLine);
		status_label.TooltipText = text;
	}

	private void UpdateZoom ()
	{
		bool hasDocument = workspace.HasOpenDocuments;
		double zoom = hasDocument ? workspace.Scale : 1;
		bool isOriginalSize = zoom == 1;

		zoom_slider.Sensitive = hasDocument;
		quick_size_button.Sensitive = hasDocument;
		quick_size_button.IconName = isOriginalSize ? Icons.ViewZoomWindow : Icons.ViewZoom100;
		quick_size_button.TooltipText = isOriginalSize ? view.ZoomToWindow.Label : view.ActualSize.Label;

		is_updating_slider = true;
		zoom_slider.SetValue (ZoomSliderScale.ToPosition (zoom));
		is_updating_slider = false;
	}

	private void ToggleQuickSize ()
	{
		if (workspace.Scale == 1)
			view.ZoomToWindow.Activate ();
		else
			view.ActualSize.Activate ();
	}

	private void ApplySlider ()
	{
		if (is_updating_slider || !workspace.HasOpenDocuments)
			return;

		double zoom = ZoomSliderScale.ToZoom (zoom_slider.GetValue ());

		// The change of the text also changes the zoom.
		view.ZoomComboBox.ComboBox.GetEntry ().SetText (ViewActions.ToPercent (zoom));
	}
}
