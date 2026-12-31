//
// MainWindow.cs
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
using System.Linq;
using Mono.Addins;
using Pinta.Core;
using Pinta.Docking;
using Pinta.Gui.Widgets;
using Pinta.Resources;
using Pinta.Tools;

namespace Pinta;

internal sealed class MainWindow
{
	readonly Adw.Application app;
	// NRT - Created in OnActivated
	WindowShell window_shell = null!;
	DockNotebook notebook = null!;
	FloatingWindowLayer floating_windows = null!;
	ColorsPanel colors_panel = null!;
	Gio.Menu menu_bar = null!;
	Gio.Menu image_list_menu = null!;
	Gio.Menu help_menu = null!;

	AppearanceController appearance = null!;

	private int main_thread_id = -1;
	private Gtk.DropTarget drop_target = null!;

	public MainWindow (Adw.Application app)
	{
		this.app = app;

		// Set the human-readable application name, used by e.g. gtk_recent_manager_add_item().
		GLib.Functions.SetApplicationName (PintaCore.ApplicationName);
	}

	/// <summary>
	/// Performs any initialization that is not related to showing a new
	/// window (i.e. the Activate () method).
	/// In particular, the application menu must be initialized here in order to
	/// appear in the application window later (Gtk.Application.Menubar).
	/// </summary>
	public void Startup ()
	{
		CreateMainMenu ();
	}

	public void Activate ()
	{
		// Build our window
		CreateWindow ();

		// Initialize interface things
		_ = new ActionHandlers ();

		PintaCore.Chrome.InitializeProgessDialog (new ProgressDialog (PintaCore.Chrome));
		PintaCore.Chrome.InitializeErrorDialogHandler (ErrorDialog.ShowError);
		PintaCore.Chrome.InitializeMessageDialog (ErrorDialog.ShowMessage);
		PintaCore.Chrome.InitializeSimpleEffectDialog (SimpleEffectDialog.Launch);

		PintaCore.Initialize ();

		// Apply the appearance that was chosen in the Settings window
		appearance = new AppearanceController (PintaCore.Preferences);

		// The tools read their settings when they are created or first shown, so the
		// defaults need to be in place before the extensions are initialized.
		ToolDefaults.Apply (PintaCore.Settings);
		PintaCore.Workspace.SelectionHandler.LoadSettings (PintaCore.Settings);

		// Initialize extensions
		string addins_dir = System.IO.Path.Combine (PintaCore.Settings.GetUserSettingsDirectory (), "addins");
		AddinManager.Initialize (addins_dir);

		AddinManager.Registry.Update ();
		var setupService = new AddinSetupService (AddinManager.Registry);
		if (!setupService.AreRepositoriesRegistered ())
			setupService.RegisterRepositories (true);

		// Look out for any changes in extensions
		main_thread_id = Environment.CurrentManagedThreadId;
		AddinManager.AddExtensionNodeHandler (typeof (IExtension), OnExtensionChanged);

		// Load the user's previous settings
		LoadUserSettings ();
		PintaCore.Actions.App.BeforeQuit += delegate { SaveUserSettings (); };

		// We support drag and drop for URIs, which are converted into a Gdk.FileList.
		drop_target = Gtk.DropTarget.New (Gdk.FileList.GetGType (), Gdk.DragAction.Copy);
		drop_target.OnDrop += HandleDrop;
		window_shell.Window.AddController (drop_target);

		// Handle a few main window specific actions
		window_shell.Window.OnCloseRequest += HandleCloseRequest;

		// Add custom key handling during the capture phase. For example, this ensures that the "-" key
		// can be typed into the dash pattern box instead of being handled as a shortcut
		var key_controller = Gtk.EventControllerKey.New ();
		key_controller.SetPropagationPhase (Gtk.PropagationPhase.Capture);
		key_controller.OnKeyPressed += HandleGlobalKeyPress;
		key_controller.OnKeyReleased += HandleGlobalKeyRelease;
		window_shell.Window.AddController (key_controller);

		// Another window receives the release of the key.
		Gtk.Window.IsActivePropertyDefinition.Notify (window_shell.Window, (_, _) => PintaCore.Tools.ReleaseSpacebar ());

		// TODO: These need to be [re]moved when we redo zoom support
		PintaCore.Actions.View.ZoomToWindow.Activated += ZoomToWindow_Activated;
		PintaCore.Actions.View.ZoomToSelection.Activated += ZoomToSelection_Activated;

		PintaCore.Workspace.ActiveDocumentChanged += ActiveDocumentChanged;

		PintaCore.Workspace.DocumentActivated += Workspace_DocumentCreated;
		PintaCore.Workspace.DocumentClosed += Workspace_DocumentClosed;

		notebook.TabClosed += DockNotebook_TabClosed;
		notebook.ActiveTabChanged += DockNotebook_ActiveTabChanged;
		notebook.TabReordered += (_, args) => PintaCore.Workspace.MoveDocument (((DocumentViewContent) args.Item).Document, args.Position);
	}

	private void Workspace_DocumentClosed (object? sender, DocumentEventArgs e)
	{
		var canvas_window = (CanvasWindow) e.Document.Workspace.CanvasWindow;
		var tab = FindTabWithCanvas (canvas_window);

		if (tab != null)
			notebook.RemoveTab (tab);

		canvas_window.DisconnectHandlers ();
		floating_windows.QueueUpdate ();
	}

	private void DockNotebook_TabClosed (object? sender, TabClosedEventArgs e)
	{
		var view = (DocumentViewContent) e.Item;

		int index = PintaCore.Workspace.OpenDocuments.IndexOf (view.Document);
		if (index < 0)
			return;

		PintaCore.Workspace.SetActiveDocument (index);
		PintaCore.Actions.File.Close.Activate ();

		if (PintaCore.Workspace.OpenDocuments.IndexOf (view.Document) < 0)
			return;

		// User must have canceled the close
		e.Cancel = true;
	}

	private void DockNotebook_ActiveTabChanged (object? sender, EventArgs e)
	{
		floating_windows.QueueUpdate ();

		var item = notebook.ActiveItem;

		if (item == null)
			return;

		var view = (DocumentViewContent) item;

		int index = PintaCore.Workspace.OpenDocuments.IndexOf (view.Document);
		PintaCore.Workspace.SetActiveDocument (index);
		((CanvasWindow) view.Widget).Canvas.Cursor = PintaCore.Tools.CurrentTool?.CurrentCursor;
	}

	private void Workspace_DocumentCreated (object? sender, DocumentEventArgs e)
	{
		var doc = e.Document;

		CanvasWindow canvas = new (
			PintaCore.Chrome,
			PintaCore.Tools,
			doc,
			PintaCore.CanvasGrid,
			PintaCore.Preferences) {
			RulersVisible = PintaCore.Actions.View.Rulers.Value,
			RulerMetric = GetCurrentRulerMetric ()
		};
		doc.Workspace.CanvasWindow = canvas;
		doc.Workspace.Canvas = canvas.Canvas;

		DocumentViewContent my_content = new (doc, canvas);

		notebook.AppendTab (my_content);

		// Zoom to window only on first show (if we do it always, it will be called on every resize)
		// Note: this does seem to allow a small flicker where large images are shown at 100% zoom before
		// zooming out (Bug 1959673)
		// If the canvas is turned into a custom Gtk.Widget subclass in the future, this could
		// perhaps be done on the first measurement request

		bool canvasHasBeenShown = false;

		Gtk.Viewport view = (Gtk.Viewport) doc.Workspace.Canvas.Parent!;
		view.Hadjustment!.OnChanged += (o, e2) => {
			if (canvasHasBeenShown)
				return;

			GLib.Functions.IdleAdd (
				0,
				() => {
					ZoomToWindow_Activated (o, e);
					PintaCore.Workspace.Invalidate ();
					return false;
				}
			);

			canvasHasBeenShown = true;
		};

		PintaCore.Actions.View.Rulers.Toggled += (active, _) => { canvas.RulersVisible = active; };
		PintaCore.Actions.View.RulerMetricChanged += (_, _) => canvas.RulerMetric = GetCurrentRulerMetric ();

		canvas.VisibleAreaChanged += (_, _) => floating_windows.QueueUpdate ();
	}

	private static MetricType GetCurrentRulerMetric ()
	{
		GLib.Variant state = PintaCore.Actions.View.RulerMetric.GetState () ??
			throw new InvalidOperationException ("action should not be stateless");

		return (MetricType) state.GetInt32 ();
	}

	private bool HandleGlobalKeyPress (
		Gtk.EventControllerKey controller,
		Gtk.EventControllerKey.KeyPressedSignalArgs args)
	{
		// Give the widget that has focus a first shot at handling the event.
		// Otherwise, key presses may be intercepted by shortcuts for menu items.
		if (SendToFocusWidget (controller))
			return true;

		// Give the Canvas (and by extension the tools)
		// first shot at handling the event if
		// the mouse pointer is on the canvas
		if (PintaCore.Workspace.HasOpenDocuments) {
			var canvas_window = (CanvasWindow) PintaCore.Workspace.ActiveWorkspace.CanvasWindow;

			if ((canvas_window.HasFocus || canvas_window.IsMouseOnCanvas) &&
				 canvas_window.DoKeyPressEvent (controller, args)) {
				return true;
			}
		}

		// If the canvas/tool didn't consume it, see if its a toolbox shortcut
		if (!args.State.HasModifierKey () && PintaCore.Tools.SetCurrentTool (args.GetKey ()))
			return true;

		// We return 'false' to indicate that nobody consumed it
		if (args.State.HasModifierKey ())
			return false;

		// Finally, see if it is a shortcut for the colors.
		switch (args.GetKey ().ToUpper ().Value) {
			case Gdk.Constants.KEY_X:
				PintaCore.Palette.SwapColors ();
				return true;
			case Gdk.Constants.KEY_C:
				colors_panel.SwitchTarget ();
				return true;
			default:
				return false;
		}
	}

	private void HandleGlobalKeyRelease (
		Gtk.EventControllerKey controller,
		Gtk.EventControllerKey.KeyReleasedSignalArgs args)
	{
		// The key has to be released even if the focus or the mouse pointer has left the canvas.
		if (args.Keyval == Gdk.Constants.KEY_space)
			PintaCore.Tools.ReleaseSpacebar ();

		if (SendToFocusWidget (controller) || !PintaCore.Workspace.HasOpenDocuments)
			return;

		// Give the Canvas (and by extension the tools)
		// first shot at handling the event if
		// the mouse pointer is on the canvas
		var canvas_window = (CanvasWindow) PintaCore.Workspace.ActiveWorkspace.CanvasWindow;

		if (canvas_window.HasFocus || canvas_window.IsMouseOnCanvas)
			canvas_window.DoKeyReleaseEvent (controller, args);
	}

	private bool SendToFocusWidget (Gtk.EventControllerKey key_controller)
	{
		var widget = window_shell.Window.FocusWidget;
		if (widget != null && key_controller.Forward (widget)) return true;
		return false;
	}

	// Called when an extension node is added or removed
	// Note this may be called from any thread, not just the main UI thread!
	private void OnExtensionChanged (object s, ExtensionNodeEventArgs args)
	{
		// Run synchronously if invoked from the main thread, e.g. when loading
		// addins at startup we require them to be immediately loaded.
		if (Environment.CurrentManagedThreadId == main_thread_id)
			UpdateExtension (args);
		else {
			// Otherwise, schedule the addin to be loaded/unloaded from the main thread
			// in case it touches the UI, e.g. to update menu items.
			GLib.Functions.IdleAdd (GLib.Constants.PRIORITY_DEFAULT_IDLE, () => {
				UpdateExtension (args);
				return false;
			});
		}
	}

	private static void UpdateExtension (ExtensionNodeEventArgs args)
	{
		if (args.Change == ExtensionChange.Add) {
			try {
				IExtension extension = (IExtension) args.ExtensionObject;
				extension.Initialize ();
			} catch (Exception e) {
				// Translators: {0} is the name of an add-in.
				string body = Translations.GetString ("The '{0}' add-in may not be compatible with this version of Peters Paint", args.ExtensionNode.Addin.Id);
				_ = PintaCore.Chrome.ShowErrorDialog (
					PintaCore.Chrome.MainWindow,
					Translations.GetString ("Failed to initialize add-in"),
					body, e.ToString ());
			}
		} else {
			IExtension extension = (IExtension) args.ExtensionObject;
			extension.Uninitialize ();
		}
	}

	private void CreateWindow ()
	{
		// Check for stored window settings
		int width = PintaCore.Settings.GetSetting (SettingNames.WINDOW_SIZE_WIDTH, 1100);
		int height = PintaCore.Settings.GetSetting (SettingNames.WINDOW_SIZE_HEIGHT, 750);
		bool maximize = PintaCore.Settings.GetSetting (SettingNames.WINDOW_MAXIMIZED, true);

		ResourceLoader.LoadCssStyles ("style.css");

		window_shell = new WindowShell (
			app,
			"PetersPaint.GenericWindow",
			PintaCore.ApplicationName,
			width,
			height,
			maximize);

		notebook = new DockNotebook ();
		PintaCore.Chrome.InitializeImageTabsNotebook (notebook);

		CreateMainBars ();
		CreateToolToolBar ();
		CreateWorkspace ();
		CreateStatusBar ();

		app.AddWindow (window_shell.Window);

		PintaCore.Chrome.InitializeApplication (app);
		PintaCore.Chrome.InitializeWindowShell (window_shell.Window);
	}

	private void CreateMainMenu ()
	{
		bool isMac = PintaCore.System.OperatingSystem == OS.Mac;

		Gio.Menu fileMenu = Gio.Menu.New ();
		Gio.Menu editMenu = Gio.Menu.New ();
		Gio.Menu viewMenu = Gio.Menu.New ();
		Gio.Menu imageMenu = Gio.Menu.New ();
		Gio.Menu layersMenu = Gio.Menu.New ();
		Gio.Menu adjustmentsMenu = Gio.Menu.New ();
		Gio.Menu effectsMenu = Gio.Menu.New ();
		Gio.Menu devMenu = Gio.Menu.New ();
		Gio.Menu addinsMenu = Gio.Menu.New ();
		Gio.Menu imageListMenu = Gio.Menu.New ();
		Gio.Menu helpMenu = Gio.Menu.New ();

		// The same menus as in Paint.NET. The settings and the help are at the right side of the window.
		Gio.Menu menuBar = Gio.Menu.New ();
		menuBar.AppendSubmenu (Translations.GetString ("_File"), fileMenu);
		menuBar.AppendSubmenu (Translations.GetString ("_Edit"), editMenu);
		menuBar.AppendSubmenu (Translations.GetString ("_View"), viewMenu);
		menuBar.AppendSubmenu (Translations.GetString ("_Image"), imageMenu);
		menuBar.AppendSubmenu (Translations.GetString ("_Layers"), layersMenu);
		menuBar.AppendSubmenu (Translations.GetString ("_Adjustments"), adjustmentsMenu);
		menuBar.AppendSubmenu (Translations.GetString ("Effe_cts"), effectsMenu);
		menuBar.AppendSubmenu (Translations.GetString ("_Dev"), devMenu);

		// --- Global initializations

		if (isMac) {
			app.Menubar = menuBar;

			// Since GTK 4.14 there is an autogenerated Application menu, so we just need
			// to register actions with matching names for About, Quit, etc
			// https://gitlab.gnome.org/GNOME/gtk/-/issues/6762
			PintaCore.Actions.App.RegisterActions (app);
		}
		PintaCore.Actions.File.RegisterActions (app, fileMenu);
		PintaCore.Actions.Edit.RegisterActions (app, editMenu);
		PintaCore.Actions.App.RegisterSettingsAction (app);
		PintaCore.Actions.View.RegisterActions (app, viewMenu);
		PintaCore.Actions.Image.RegisterActions (app, imageMenu);
		PintaCore.Actions.Layers.RegisterActions (app, layersMenu);
		PintaCore.Actions.Addins.RegisterActions (app, addinsMenu);
		PintaCore.Actions.Window.RegisterActions (app, imageListMenu);
		PintaCore.Actions.Dev.RegisterActions (app, devMenu);
		PintaCore.Actions.Help.RegisterActions (app, helpMenu);

		Gio.Menu addinsSection = Gio.Menu.New ();
		addinsSection.AppendSubmenu (Translations.GetString ("A_dd-ins"), addinsMenu);
		helpMenu.InsertSection (Math.Max (0, helpMenu.GetNItems () - 1), null, addinsSection);

		PintaCore.Actions.Effects.RegisterActions (app, effectsMenu);

		PintaCore.Chrome.InitializeMainMenu (adjustmentsMenu, effectsMenu);

		// --- References to keep

		menu_bar = menuBar;
		image_list_menu = imageListMenu;
		help_menu = helpMenu;
	}

	private void CreateMainBars ()
	{
		Gtk.PopoverMenuBar? menuBar = PintaCore.System.OperatingSystem == OS.Mac
			? null
			: Gtk.PopoverMenuBar.NewFromModel (menu_bar);

		if (menuBar is not null)
			MenuIcons.Enable (menuBar);

		Gtk.Box toolBar = GtkExtensions.CreateToolBar ();
		toolBar.Name = "main_toolbar";
		PintaCore.Actions.CreateToolBar (toolBar);
		PintaCore.Chrome.InitializeMainToolBar (toolBar);

		ImageListBar imageList = new (notebook, image_list_menu, PintaCore.Actions.File.CreateTabMenu ());
		PintaCore.Chrome.InitializeImageList (imageList);

		window_shell.CreateMainBars (menuBar, toolBar, imageList, CreateWindowButtons ());
	}

	/// <summary>
	/// Creates the buttons at the upper right side of the window.
	/// </summary>
	private Gtk.Box CreateWindowButtons ()
	{
		WindowActions window = PintaCore.Actions.Window;

		Gtk.MenuButton helpButton = new () {
			IconName = Icons.Help,
			MenuModel = help_menu,
			TooltipText = Translations.GetString ("Help"),
			CanFocus = false,
		};
		helpButton.AddCssClass (AdwaitaStyles.Flat);
		MenuIcons.Enable (helpButton);

		// The help menu is not a part of the menu bar, but it has the same kind of shortcut key.
		Gtk.ShortcutController shortcutController = Gtk.ShortcutController.New ();
		shortcutController.SetScope (Gtk.ShortcutScope.Global);
		shortcutController.AddShortcut (Gtk.Shortcut.New (
			Gtk.KeyvalTrigger.New (Gdk.Constants.KEY_h, Gdk.ModifierType.AltMask),
			Gtk.CallbackAction.New ((_, _) => {
				helpButton.Popup ();
				return true;
			})));
		helpButton.AddController (shortcutController);

		Gtk.Box result = GtkExtensions.CreateToolBar ();
		result.AppendMultiple ([
			CreateWindowButton (window.Tools),
			CreateWindowButton (window.History),
			CreateWindowButton (window.Layers),
			CreateWindowButton (window.Colors),
			GtkExtensions.CreateToolBarSeparator (),
			PintaCore.Actions.App.Settings.CreateToolBarItem (),
			helpButton]);
		return result;
	}

	/// <summary>
	/// Creates a button to show or hide a floating window. A click with Ctrl+Shift moves the window to its original position.
	/// </summary>
	private static Gtk.Widget CreateWindowButton (FloatingWindowCommands commands)
	{
		Gtk.Widget result = commands.Show.CreateToolBarItem ();

		Gtk.GestureClick resetGesture = Gtk.GestureClick.New ();
		resetGesture.SetPropagationPhase (Gtk.PropagationPhase.Capture);
		resetGesture.OnPressed += (_, _) => {
			Gdk.ModifierType state = resetGesture.GetCurrentEventState ();

			if (!state.IsControlPressed () || !state.IsShiftPressed ())
				return;

			resetGesture.SetState (Gtk.EventSequenceState.Claimed);
			commands.Reset.Activate ();
		};
		result.AddController (resetGesture);

		return result;
	}

	private void CreateToolToolBar ()
	{
		Gtk.Box tool_toolbar = window_shell.CreateToolOptionsBar ("tool_toolbar");
		PintaCore.Chrome.InitializeToolToolBar (tool_toolbar);
	}

	private void CreateStatusBar ()
	{
		StatusBarWidget statusbar = new (
			PintaCore.Chrome,
			PintaCore.Workspace,
			PintaCore.Actions.View) {
			Name = "statusbar",
		};

		window_shell.Append (statusbar);

		PintaCore.Chrome.InitializeStatusBar (statusbar);
	}

	private void CreateWorkspace ()
	{
		notebook.AddCssClass (Styles.Workspace);

		floating_windows = new FloatingWindowLayer (notebook, PintaCore.Preferences) {
			Vexpand = true,
			GetImageArea = GetImageArea,
		};

		colors_panel = new ColorsPanel (
			PintaCore.Palette,
			PintaCore.Chrome,
			PintaCore.Settings,
			PintaCore.Actions.Edit.CreatePaletteMenu (),
			showSliders: DefaultLayout.IsLargeMonitor ());
		colors_panel.SizeChanged += (_, _) => floating_windows.QueueUpdate ();

		FloatingWindow colors = ColorsPad.Create (colors_panel, DefaultLayout.PlaceColors);
		FloatingWindow tools = ToolsPad.Create (PintaCore.Tools, workspace => DefaultLayout.PlaceTools (workspace, colors));
		FloatingWindow layers = LayersPad.Create (PintaCore.Actions.Layers, DefaultLayout.PlaceLayers);
		FloatingWindow history = HistoryPad.Create (PintaCore.Actions.Edit, DefaultLayout.PlaceHistory);

		AddFloatingWindow (tools, PintaCore.Actions.Window.Tools);
		AddFloatingWindow (history, PintaCore.Actions.Window.History);
		AddFloatingWindow (layers, PintaCore.Actions.Window.Layers);
		AddFloatingWindow (colors, PintaCore.Actions.Window.Colors);

		PintaCore.Actions.Window.ResetWindowLocations.Activated += (_, _) => {
			foreach (FloatingWindow window in (FloatingWindow[]) [tools, history, layers, colors])
				floating_windows.ResetWindow (window);
		};

		window_shell.Append (floating_windows);
	}

	private void AddFloatingWindow (FloatingWindow window, FloatingWindowCommands commands)
	{
		floating_windows.AddWindow (window);

		commands.Show.Toggled += (value, _) => floating_windows.ShowWindow (window, value);
		commands.Reset.Activated += (_, _) => {
			commands.Show.Value = true;
			floating_windows.ResetWindow (window);
		};

		window.CloseClicked += (_, _) => commands.Show.Value = false;
	}

	/// <returns>null if there is no image</returns>
	private RectangleI? GetImageArea ()
		=> PintaCore.Workspace.HasOpenDocuments
			? ((CanvasWindow) PintaCore.Workspace.ActiveWorkspace.CanvasWindow).GetVisibleImageArea (floating_windows)
			: null;

	private void LoadUserSettings ()
	{
		floating_windows.LoadSettings (PintaCore.Settings);

		// Select the default tool. It might be missing if it came from an add-in that has been removed.
		if (!PintaCore.Tools.SetCurrentTool (ToolDefaults.GetDefaultTool (PintaCore.Settings)))
			PintaCore.Tools.SetCurrentTool (ToolDefaults.FactoryDefaultTool);

		PintaCore.Actions.View.Rulers.Value = PintaCore.Settings.GetSetting (SettingNames.RULER_SHOWN, false);
		PintaCore.Actions.View.ToolBar.Value = PintaCore.Settings.GetSetting (SettingNames.TOOLBAR_SHOWN, true);
		PintaCore.Actions.View.StatusBar.Value = PintaCore.Settings.GetSetting (SettingNames.STATUSBAR_SHOWN, true);
		PintaCore.Actions.View.ImageTabs.Value = PintaCore.Settings.GetSetting (SettingNames.IMAGE_TABS_SHOWN, true);

		WindowActions window = PintaCore.Actions.Window;
		window.Tools.Show.Value = PintaCore.Settings.GetSetting (SettingNames.TOOLS_WINDOW_SHOWN, true);
		window.History.Show.Value = PintaCore.Settings.GetSetting (SettingNames.HISTORY_WINDOW_SHOWN, false);
		window.Layers.Show.Value = PintaCore.Settings.GetSetting (SettingNames.LAYERS_WINDOW_SHOWN, true);
		window.Colors.Show.Value = PintaCore.Settings.GetSetting (SettingNames.COLORS_WINDOW_SHOWN, true);

		string dialog_uri = PintaCore.Settings.GetSetting (SettingNames.LAST_DIALOG_DIRECTORY, PintaCore.RecentFiles.DefaultDialogDirectory?.GetUri () ?? "");
		PintaCore.RecentFiles.LastDialogDirectory = Gio.FileHelper.NewForUri (dialog_uri);
		PintaCore.RecentFiles.LoadFiles (PintaCore.Settings.GetSetting (SettingNames.RECENT_FILES, ""));

		MetricType ruler_metric = (MetricType) PintaCore.Settings.GetSetting (SettingNames.RULER_METRIC, (int) MetricType.Pixels);
		PintaCore.Actions.View.RulerMetric.Activate (GLib.Variant.NewInt32 ((int) ruler_metric));
	}

	private void SaveUserSettings ()
	{
		floating_windows.SaveSettings (PintaCore.Settings);

		// Don't store the maximized height if the window is maximized
		if (!window_shell.Window.IsMaximized ()) {
			PintaCore.Settings.PutSetting (SettingNames.WINDOW_SIZE_WIDTH, window_shell.Window.GetWidth ());
			PintaCore.Settings.PutSetting (SettingNames.WINDOW_SIZE_HEIGHT, window_shell.Window.GetHeight ());
		}

		PintaCore.Settings.PutSetting (SettingNames.RULER_METRIC, (int) GetCurrentRulerMetric ());
		PintaCore.Settings.PutSetting (SettingNames.WINDOW_MAXIMIZED, window_shell.Window.IsMaximized ());
		PintaCore.Settings.PutSetting (SettingNames.RULER_SHOWN, PintaCore.Actions.View.Rulers.Value);
		PintaCore.Settings.PutSetting (SettingNames.IMAGE_TABS_SHOWN, PintaCore.Actions.View.ImageTabs.Value);
		PintaCore.Settings.PutSetting (SettingNames.TOOLBAR_SHOWN, PintaCore.Actions.View.ToolBar.Value);
		PintaCore.Settings.PutSetting (SettingNames.STATUSBAR_SHOWN, PintaCore.Actions.View.StatusBar.Value);
		PintaCore.Settings.PutSetting (SettingNames.TOOLS_WINDOW_SHOWN, PintaCore.Actions.Window.Tools.Show.Value);
		PintaCore.Settings.PutSetting (SettingNames.HISTORY_WINDOW_SHOWN, PintaCore.Actions.Window.History.Show.Value);
		PintaCore.Settings.PutSetting (SettingNames.LAYERS_WINDOW_SHOWN, PintaCore.Actions.Window.Layers.Show.Value);
		PintaCore.Settings.PutSetting (SettingNames.COLORS_WINDOW_SHOWN, PintaCore.Actions.Window.Colors.Show.Value);
		PintaCore.Settings.PutSetting (SettingNames.LAST_DIALOG_DIRECTORY, PintaCore.RecentFiles.LastDialogDirectory?.GetUri () ?? "");
		PintaCore.Settings.PutSetting (SettingNames.RECENT_FILES, PintaCore.RecentFiles.SerializeFiles ());

		PintaCore.Settings.DoSaveSettingsBeforeQuit ();
	}

	#region Action Handlers
	private bool HandleCloseRequest (object o, EventArgs args)
	{
		PintaCore.Actions.App.Exit.Activate ();

		// Stop the default handler from running so the user can cancel quitting.
		return true;
	}

	private bool HandleDrop (Gtk.DropTarget sender, Gtk.DropTarget.DropSignalArgs args)
	{
		if (args.Value.GetBoxed (Gdk.FileList.GetGType ()) is not Gdk.FileList file_list)
			return false;

		foreach (Gio.File file in file_list.GetFilesHelper ()) {
			if (!PintaCore.Workspace.OpenFile (file))
				continue;

			if (file.GetUriScheme () is string scheme &&
			   (scheme.StartsWith ("http") || scheme.StartsWith ("ftp"))) {
				// If the file was likely dragged from a browser, mark as not having a file
				// so that the user must choose a new file to save to instead of hitting a permission error.
				PintaCore.Workspace.ActiveDocument.ClearFileReference ();
			} else {
				PintaCore.RecentFiles.AddFile (file);
			}
		}

		return true;
	}

	private void ZoomToSelection_Activated (object sender, EventArgs e)
	{
		PintaCore.Workspace.ActiveWorkspace.ZoomToCanvasRectangle (PintaCore.Workspace.ActiveDocument.Selection.GetBounds ());
	}

	private void ZoomToWindow_Activated (object sender, EventArgs e)
	{
		// The image is small enough to fit in the window
		if (PintaCore.Workspace.ImageFitsInWindow) {
			PintaCore.Actions.View.ActualSize.Activate ();
		} else {
			int image_x = PintaCore.Workspace.ImageSize.Width;
			int image_y = PintaCore.Workspace.ImageSize.Height;

			var canvas_viewport = PintaCore.Workspace.ActiveWorkspace.Canvas.Parent!;

			int window_x = canvas_viewport.GetAllocatedWidth ();
			int window_y = canvas_viewport.GetAllocatedHeight ();

			double ratio =
				(image_x / (double) window_x >= image_y / (double) window_y)
				? (window_x - 20) / (double) image_x
				: (window_y - 20) / (double) image_y;

			// The image is more constrained by width than height

			PintaCore.Workspace.Scale = ratio;
			PintaCore.Actions.View.SuspendZoomUpdate ();
			PintaCore.Actions.View.ZoomComboBox.ComboBox.GetEntry ().SetText (ViewActions.ToPercent (PintaCore.Workspace.Scale));
			PintaCore.Actions.View.ResumeZoomUpdate ();
		}

		PintaCore.Actions.View.ZoomToWindowActivated = true;
	}
	#endregion


	private void ActiveDocumentChanged (object? sender, EventArgs e)
	{
		if (!PintaCore.Workspace.HasOpenDocuments)
			return;

		PintaCore.Actions.View.SuspendZoomUpdate ();
		PintaCore.Actions.View.ZoomComboBox.ComboBox.GetEntry ().SetText (ViewActions.ToPercent (PintaCore.Workspace.Scale));
		PintaCore.Actions.View.ResumeZoomUpdate ();

		var doc = PintaCore.Workspace.ActiveDocument;
		var tab = FindTabWithCanvas ((CanvasWindow) doc.Workspace.CanvasWindow);

		if (tab != null)
			notebook.ActiveItem = tab;

		doc.Workspace.GrabFocusToCanvas ();
	}

	private IDockNotebookItem? FindTabWithCanvas (CanvasWindow canvas_window) =>
		notebook.Items
		.Where (i => ((CanvasWindow) i.Widget) == canvas_window)
		.FirstOrDefault ();
}
