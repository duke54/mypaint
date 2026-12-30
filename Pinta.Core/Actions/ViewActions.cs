//
// ViewActions.cs
//
// Author:
//       Jonathan Pobst <monkey@jpobst.com>
//
// Copyright (c) 2010 Jonathan Pobst
//
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in
// all copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
// THE SOFTWARE.

using System;
using System.Collections.Immutable;
using System.Globalization;

namespace Pinta.Core;

public sealed class ViewActions
{
	public Command ZoomIn { get; }
	public Command ZoomOut { get; }
	public Command ZoomToWindow { get; }
	public Command ZoomToSelection { get; }
	public Command ActualSize { get; }
	public ToggleCommand ToolBar { get; }
	public ToggleCommand ImageTabs { get; }
	public ToggleCommand PixelGrid { get; }
	public Command EditCanvasGrid { get; }
	public ToggleCommand StatusBar { get; }
	public ToggleCommand Rulers { get; }

	/// <summary>
	/// The unit of the rulers and of the numbers in the status bar.
	/// </summary>
	public Gio.SimpleAction RulerMetric { get; }
	public event EventHandler? RulerMetricChanged;

	public Command Fullscreen { get; }

	public ToolBarComboBox ZoomComboBox { get; }
	public ImmutableArray<string> ZoomCollection { get; }

	private string old_zoom_text = "";
	private bool zoom_to_window_activated = false;

	public bool ZoomToWindowActivated {
		get => zoom_to_window_activated;
		set {
			zoom_to_window_activated = value;
			old_zoom_text = ZoomComboBox.ComboBox.GetActiveText ()!;
		}
	}

	private readonly ChromeManager chrome;
	private readonly WorkspaceManager workspace;
	private readonly WindowActions window;
	public ViewActions (ChromeManager chrome, WorkspaceManager workspace, WindowActions window)
	{
		ZoomIn = new Command (
			"ZoomIn",
			Translations.GetString ("Zoom In"),
			null,
			Resources.Icons.ViewZoomIn,
			shortcuts: ["<Primary>plus", "<Primary>equal", "equal", "<Primary>KP_Add", "KP_Add"]);

		ZoomOut = new Command (
			"ZoomOut",
			Translations.GetString ("Zoom Out"),
			null,
			Resources.Icons.ViewZoomOut,
			shortcuts: ["<Primary>minus", "<Primary>underscore", "minus", "<Primary>KP_Subtract", "KP_Subtract"]);

		ZoomToWindow = new Command (
			"ZoomToWindow",
			Translations.GetString ("Zoom to Window"),
			null,
			Resources.Icons.ViewZoomWindow,
			shortcuts: ["<Primary>B"]);

		ZoomToSelection = new Command (
			"ZoomToSelection",
			Translations.GetString ("Zoom to Selection"),
			null,
			Resources.Icons.ViewZoomSelection,
			shortcuts: ["<Primary><Shift>B"]);

		ActualSize = new Command (
			"ActualSize",
			Translations.GetString ("Actual Size"),
			null,
			Resources.Icons.ViewZoom100,
			shortcuts: ["<Primary>0", "<Primary><Shift>A"]);

		ToolBar = new ToggleCommand (
			"Toolbar",
			Translations.GetString ("Toolbar"),
			null,
			null);

		ImageTabs = new ToggleCommand (
			"ImageTabs",
			Translations.GetString ("Image List"),
			null,
			null);

		PixelGrid = new ToggleCommand (
			"PixelGrid",
			Translations.GetString ("Pixel Grid"),
			null,
			Resources.Icons.ViewGrid);

		EditCanvasGrid = new Command (
			"EditCanvasGrid",
			Translations.GetString ("Canvas Grid..."),
			null,
			Resources.Icons.ViewGrid);

		StatusBar = new ToggleCommand (
			"Statusbar",
			Translations.GetString ("Status Bar"),
			null,
			null);

		Rulers = new ToggleCommand (
			"Rulers",
			Translations.GetString ("Rulers"),
			null,
			Resources.Icons.ViewRulers);

		RulerMetric = Gio.SimpleAction.NewStateful ( // TODO: Make `Command`
			"rulermetric",
			GtkExtensions.IntVariantType,
			GLib.Variant.NewInt32 (0));
		RulerMetric.OnNotify += (_, args) => {
			if (args.Pspec.GetName () == "state")
				RulerMetricChanged?.Invoke (this, EventArgs.Empty);
		};

		Fullscreen = new Command (
			"Fullscreen",
			Translations.GetString ("Fullscreen"),
			null,
			Resources.Icons.FileNew,
			shortcuts: ["F11"]);

		ZoomCollection = default_zoom_levels;
		ZoomComboBox = new ToolBarComboBox (76, DefaultZoomIndex (), true, ZoomCollection);
		ZoomComboBox.ComboBox.GetEntry ().WidthChars = 6;
		ZoomComboBox.ComboBox.GetEntry ().MaxWidthChars = 6;

		// The toolbar is shown by default.
		ToolBar.Value = true;
		ImageTabs.Value = true;
		StatusBar.Value = true;

		this.chrome = chrome;
		this.workspace = workspace;
		this.window = window;
	}

	private static readonly ImmutableArray<string> default_zoom_levels = [
		ToPercent (36),
		ToPercent (24),
		ToPercent (16),
		ToPercent (12),
		ToPercent (8),
		ToPercent (7),
		ToPercent (6),
		ToPercent (5),
		ToPercent (4),
		ToPercent (3),
		ToPercent (2),
		ToPercent (1.75),
		ToPercent (1.5),
		ToPercent (1.25),
		ToPercent (1),
		ToPercent (0.66),
		ToPercent (0.5),
		ToPercent (0.33),
		ToPercent (0.25),
		ToPercent (0.16),
		ToPercent (0.12),
		ToPercent (0.08),
		ToPercent (0.05),
		Translations.GetString ("Window")
	];

	#region Initialization

	public void RegisterActions (Gtk.Application app, Gio.Menu menu)
	{
		Gio.Menu zoom_section = Gio.Menu.New ();
		zoom_section.AppendItem (ZoomIn.CreateMenuItem ());
		zoom_section.AppendItem (ZoomOut.CreateMenuItem ());
		zoom_section.AppendItem (ZoomToWindow.CreateMenuItem ());
		zoom_section.AppendItem (ZoomToSelection.CreateMenuItem ());
		zoom_section.AppendItem (ActualSize.CreateMenuItem ());

		Gio.Menu grid_section = Gio.Menu.New ();
		grid_section.AppendItem (PixelGrid.CreateMenuItem ());
		grid_section.AppendItem (Rulers.CreateMenuItem ());

		Gio.Menu show_hide_menu = Gio.Menu.New ();
		show_hide_menu.AppendItem (ToolBar.CreateMenuItem ());
		show_hide_menu.AppendItem (ImageTabs.CreateMenuItem ());
		show_hide_menu.AppendItem (StatusBar.CreateMenuItem ());

		// These commands don't exist in Paint.NET.
		Gio.Menu additional_section = Gio.Menu.New ();
		additional_section.AppendItem (EditCanvasGrid.CreateMenuItem ());
		additional_section.AppendItem (window.ResetWindowLocations.CreateMenuItem ());
		additional_section.AppendSubmenu (Translations.GetString ("Show/Hide"), show_hide_menu);
		additional_section.AppendItem (Fullscreen.CreateMenuItem ());

		menu.AppendSection (null, zoom_section);
		menu.AppendSection (null, grid_section);
		menu.AppendSection (null, CreateMetricMenu ());
		menu.AppendSection (null, additional_section);

		app.AddCommands ([
			ZoomIn,
			ZoomOut,
			ActualSize,
			ZoomToWindow,
			ZoomToSelection,
			Fullscreen,
			PixelGrid,
			EditCanvasGrid,
			Rulers,
			ToolBar,
			StatusBar,
			ImageTabs,
		]);

		// TODO: Make `Command`s
		app.AddAction (RulerMetric);
	}

	/// <summary>
	/// Creates a menu for the choice of the unit of measurement.
	/// </summary>
	public Gio.Menu CreateMetricMenu ()
	{
		Gio.Menu menu = Gio.Menu.New ();
		menu.Append (Translations.GetString ("Pixels"), $"app.{RulerMetric.Name}(0)");
		menu.Append (Translations.GetString ("Inches"), $"app.{RulerMetric.Name}(1)");
		menu.Append (Translations.GetString ("Centimeters"), $"app.{RulerMetric.Name}(2)");
		return menu;
	}

	public void RegisterHandlers ()
	{
		ZoomIn.Activated += HandlePintaCoreActionsViewZoomInActivated;
		ZoomOut.Activated += HandlePintaCoreActionsViewZoomOutActivated;
		ZoomComboBox.ComboBox.OnChanged += HandlePintaCoreActionsViewZoomComboBoxComboBoxChanged;

		Gtk.EventControllerFocus focus_controller = Gtk.EventControllerFocus.New ();
		focus_controller.OnEnter += Entry_FocusInEvent;
		focus_controller.OnLeave += Entry_FocusOutEvent;
		ZoomComboBox.ComboBox.GetEntry ().AddController (focus_controller);

		ActualSize.Activated += HandlePintaCoreActionsViewActualSizeActivated;

		bool isFullscreen = false;

		Fullscreen.Activated += (foo, bar) => {
			if (!isFullscreen)
				chrome.MainWindow.Fullscreen ();
			else
				chrome.MainWindow.Unfullscreen ();

			isFullscreen = !isFullscreen;
		};
	}

	private string? temp_zoom;
	private bool suspend_zoom_change;

	private void Entry_FocusInEvent (object o, EventArgs args)
	{
		temp_zoom = ZoomComboBox.ComboBox.GetActiveText ()!;
	}

	private void Entry_FocusOutEvent (object o, EventArgs args)
	{
		string text = ZoomComboBox.ComboBox.GetActiveText ()!;

		if (!TryParsePercent (text, out var percent)) {
			ZoomComboBox.ComboBox.GetEntry ().SetText (temp_zoom!);
			return;
		}

		if (percent > 3600)
			ZoomComboBox.ComboBox.Active = 0;
	}
	#endregion

	/// <summary>
	/// Converts the string representation of a percent (with or without a '%' sign) to a numeric value
	/// </summary>
	public static bool TryParsePercent (string text, out double percent)
	{
		CultureInfo culture = CultureInfo.CurrentCulture;
		NumberFormatInfo format = culture.NumberFormat;

		// In order to use double.TryParse, we must:
		// - replace the decimal separator for percents with the regular separator.
		// - remove the percent sign. We remove both the locale's percent sign and
		//   the standard one (U+0025). When running under mono, the 'fr' locale
		//   uses U+066A but the translation string uses U+0025, so there may be a bug in Mono.
		// - remove the group separators, since they might be different from the regular
		//   group separator, and the group sizes could also be different.
		string processed =
			text
			.Replace (format.PercentGroupSeparator, string.Empty)
			.Replace (format.PercentSymbol, string.Empty)
			.Replace ("%", string.Empty)
			.Replace (format.PercentDecimalSeparator, format.NumberDecimalSeparator)
			.Trim ();

		return double.TryParse (
			processed,
			NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite,
			culture,
			out percent);
	}

	/// <summary>
	/// Convert the given number to a percentage string using the current locale.
	/// </summary>
	public static string ToPercent (double n)
	{
		string percent = (n * 100).ToString ("N0", CultureInfo.CurrentCulture);
		// Translators: This specifies the format of the zoom percentage choices
		// in the toolbar.
		return Translations.GetString ("{0}%", percent);
	}

	public void SuspendZoomUpdate ()
	{
		suspend_zoom_change = true;
	}

	public void ResumeZoomUpdate ()
	{
		suspend_zoom_change = false;
	}

	public void UpdateCanvasScale ()
	{
		string text = ZoomComboBox.ComboBox.GetActiveText ()!;

		// stay in "Zoom to Window" mode if this function was called without the zoom level being changed by the user (e.g. if the
		// image was rotated or cropped) and "Zoom to Window" mode is active
		if (text == Translations.GetString ("Window") || (ZoomToWindowActivated && old_zoom_text == text)) {
			ZoomToWindow.Activate ();
			ZoomToWindowActivated = true;
			return;
		} else {
			ZoomToWindowActivated = false;
		}


		if (!TryParsePercent (text, out var percent))
			return;

		workspace.Scale = Math.Min (percent, 3600) / 100.0;
	}

	#region Action Handlers
	private void HandlePintaCoreActionsViewActualSizeActivated (object sender, EventArgs e)
	{
		int default_zoom = DefaultZoomIndex ();
		if (ZoomComboBox.ComboBox.Active == default_zoom) return;
		ZoomComboBox.ComboBox.Active = default_zoom;
		UpdateCanvasScale ();
	}

	private void HandlePintaCoreActionsViewZoomComboBoxComboBoxChanged (object? sender, EventArgs e)
	{
		if (suspend_zoom_change)
			return;

		workspace.ActiveDocument.Workspace.ZoomManually ();
	}

	private void HandlePintaCoreActionsViewZoomOutActivated (object sender, EventArgs e)
	{
		workspace.ActiveDocument.Workspace.ZoomOut ();
	}

	private void HandlePintaCoreActionsViewZoomInActivated (object sender, EventArgs e)
	{
		workspace.ActiveDocument.Workspace.ZoomIn ();
	}
	#endregion

	/// <summary>
	/// Returns the index in the ZoomCollection of the default zoom level
	/// </summary>
	private int DefaultZoomIndex ()
	{
		return ZoomCollection.IndexOf (ToPercent (1));
	}
}
