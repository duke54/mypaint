//
// LayerActions.cs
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

namespace Pinta.Core;

public sealed class LayerActions
{
	public Command AddNewLayer { get; }
	public Command DeleteLayer { get; }
	public Command DuplicateLayer { get; }
	public Command MergeLayerDown { get; }
	public Command ImportFromFile { get; }
	public Command FlipHorizontal { get; }
	public Command FlipVertical { get; }
	public Command Rotate180 { get; }
	public Command RotateZoom { get; }
	public Command MoveLayerUp { get; }
	public Command MoveLayerDown { get; }
	public Command MoveLayerToTop { get; }
	public Command MoveLayerToBottom { get; }
	public Command GoToTopLayer { get; }
	public Command GoToLayerAbove { get; }
	public Command GoToLayerBelow { get; }
	public Command GoToBottomLayer { get; }
	public Command ToggleVisibility { get; }
	public Command Properties { get; }

	private readonly ChromeManager chrome;
	private readonly ImageConverterManager image_formats;
	private readonly RecentFileManager recent_files;
	private readonly ToolManager tools;
	private readonly WorkspaceManager workspace;
	private readonly ImageActions image;
	private readonly PreferencesManager preferences;
	public LayerActions (
		ChromeManager chrome,
		ImageConverterManager imageFormats,
		RecentFileManager recentFiles,
		ToolManager tools,
		WorkspaceManager workspace,
		ImageActions image,
		PreferencesManager preferences)
	{
		AddNewLayer = new Command (
			"addnewlayer",
			Translations.GetString ("Add New Layer"),
			null,
			Resources.Icons.LayerNew,
			shortcuts: ["<Primary><Shift>N"]);

		DeleteLayer = new Command (
			"deletelayer",
			Translations.GetString ("Delete Layer"),
			null,
			Resources.Icons.LayerDelete,
			shortcuts: ["<Primary><Shift>Delete"]);

		DuplicateLayer = new Command (
			"duplicatelayer",
			Translations.GetString ("Duplicate Layer"),
			null,
			Resources.Icons.LayerDuplicate,
			shortcuts: ["<Primary><Shift>D"]);

		MergeLayerDown = new Command (
			"mergelayerdown",
			Translations.GetString ("Merge Layer Down"),
			null,
			Resources.Icons.LayerMergeDown,
			shortcuts: ["<Primary>M"]);

		ImportFromFile = new Command (
			"importfromfile",
			Translations.GetString ("Import from File..."),
			null,
			Resources.Icons.LayerImport);

		FlipHorizontal = new Command (
			"fliplayerhorizontal",
			Translations.GetString ("Flip Horizontal"),
			null,
			Resources.Icons.LayerFlipHorizontal);

		FlipVertical = new Command (
			"fliplayervertical",
			Translations.GetString ("Flip Vertical"),
			null,
			Resources.Icons.LayerFlipVertical);

		Rotate180 = new Command (
			"rotatelayer180",
			Translations.GetString ("Rotate 180°"),
			null,
			Resources.Icons.ImageRotate180);

		RotateZoom = new Command (
			"RotateZoom",
			Translations.GetString ("Rotate / Zoom..."),
			null,
			Resources.Icons.LayerRotateZoom);

		ToggleVisibility = new Command (
			"togglelayervisibility",
			Translations.GetString ("Toggle Layer Visibility"),
			null,
			Resources.Icons.LayerProperties,
			shortcuts: ["<Primary>comma"]);

		GoToTopLayer = new Command (
			"gotolayertop",
			Translations.GetString ("Go to Top Layer"),
			null,
			Resources.Icons.LayerMoveUp,
			shortcuts: ["<Primary><Alt>Page_Up"]);

		GoToLayerAbove = new Command (
			"gotolayerabove",
			Translations.GetString ("Go to Layer Above"),
			null,
			Resources.Icons.LayerMoveUp,
			shortcuts: ["<Alt>Page_Up"]);

		GoToLayerBelow = new Command (
			"gotolayerbelow",
			Translations.GetString ("Go to Layer Below"),
			null,
			Resources.Icons.LayerMoveDown,
			shortcuts: ["<Alt>Page_Down"]);

		GoToBottomLayer = new Command (
			"gotolayerbottom",
			Translations.GetString ("Go to Bottom Layer"),
			null,
			Resources.Icons.LayerMoveDown,
			shortcuts: ["<Primary><Alt>Page_Down"]);

		MoveLayerToTop = new Command (
			"movelayertotop",
			Translations.GetString ("Move Layer to Top"),
			null,
			Resources.Icons.LayerMoveUp,
			shortcuts: ["<Primary><Alt><Shift>Page_Up"]);

		MoveLayerUp = new Command (
			"movelayerup",
			Translations.GetString ("Move Layer Up"),
			null,
			Resources.Icons.LayerMoveUp,
			shortcuts: ["<Alt><Shift>Page_Up"]);

		MoveLayerDown = new Command (
			"movelayerdown",
			Translations.GetString ("Move Layer Down"),
			null,
			Resources.Icons.LayerMoveDown,
			shortcuts: ["<Alt><Shift>Page_Down"]);

		MoveLayerToBottom = new Command (
			"movelayertobottom",
			Translations.GetString ("Move Layer to Bottom"),
			null,
			Resources.Icons.LayerMoveDown,
			shortcuts: ["<Primary><Alt><Shift>Page_Down"]);

		Properties = new Command (
			"properties",
			Translations.GetString ("Layer Properties..."),
			null,
			Resources.Icons.LayerProperties,
			shortcuts: ["F4"]);

		this.chrome = chrome;
		image_formats = imageFormats;
		recent_files = recentFiles;
		this.tools = tools;
		this.workspace = workspace;
		this.image = image;
		this.preferences = preferences;
	}

	public void RegisterActions (Gtk.Application app, Gio.Menu menu)
	{
		Gio.Menu edit_section = Gio.Menu.New ();
		edit_section.AppendItem (AddNewLayer.CreateMenuItem ());
		edit_section.AppendItem (DeleteLayer.CreateMenuItem ());
		edit_section.AppendItem (DuplicateLayer.CreateMenuItem ());
		edit_section.AppendItem (MergeLayerDown.CreateMenuItem ());
		edit_section.AppendItem (ToggleVisibility.CreateMenuItem ());

		Gio.Menu import_section = Gio.Menu.New ();
		import_section.AppendItem (ImportFromFile.CreateMenuItem ());

		Gio.Menu flip_section = Gio.Menu.New ();
		flip_section.AppendItem (FlipHorizontal.CreateMenuItem ());
		flip_section.AppendItem (FlipVertical.CreateMenuItem ());
		flip_section.AppendItem (Rotate180.CreateMenuItem ());
		flip_section.AppendItem (RotateZoom.CreateMenuItem ());

		Gio.Menu go_to_section = Gio.Menu.New ();
		go_to_section.AppendItem (GoToTopLayer.CreateMenuItem ());
		go_to_section.AppendItem (GoToLayerAbove.CreateMenuItem ());
		go_to_section.AppendItem (GoToLayerBelow.CreateMenuItem ());
		go_to_section.AppendItem (GoToBottomLayer.CreateMenuItem ());

		Gio.Menu move_section = Gio.Menu.New ();
		move_section.AppendItem (MoveLayerToTop.CreateMenuItem ());
		move_section.AppendItem (MoveLayerUp.CreateMenuItem ());
		move_section.AppendItem (MoveLayerDown.CreateMenuItem ());
		move_section.AppendItem (MoveLayerToBottom.CreateMenuItem ());

		Gio.Menu prop_section = Gio.Menu.New ();
		prop_section.AppendItem (Properties.CreateMenuItem ());

		menu.AppendSection (null, edit_section);
		menu.AppendSection (null, import_section);
		menu.AppendSection (null, flip_section);
		menu.AppendSection (null, go_to_section);
		menu.AppendSection (null, move_section);
		menu.AppendSection (null, prop_section);

		app.AddCommands ([
			AddNewLayer,
			DeleteLayer,
			DuplicateLayer,
			MergeLayerDown,
			ImportFromFile,

			FlipHorizontal,
			FlipVertical,
			Rotate180,
			RotateZoom,

			Properties,

			ToggleVisibility,

			GoToTopLayer,
			GoToLayerAbove,
			GoToLayerBelow,
			GoToBottomLayer,

			MoveLayerToTop,
			MoveLayerUp,
			MoveLayerDown,
			MoveLayerToBottom]);
	}

	public void CreateLayerWindowToolBar (Gtk.Box toolbar)
	{
		toolbar.Append (AddNewLayer.CreateToolBarItem ());
		toolbar.Append (DeleteLayer.CreateToolBarItem ());
		toolbar.Append (DuplicateLayer.CreateToolBarItem ());
		toolbar.Append (MergeLayerDown.CreateToolBarItem ());
		toolbar.Append (MoveLayerUp.CreateToolBarItem ());
		toolbar.Append (MoveLayerDown.CreateToolBarItem ());
		toolbar.Append (Properties.CreateToolBarItem ());
	}

	public void RegisterHandlers ()
	{
		AddNewLayer.Activated += HandlePintaCoreActionsLayersAddNewLayerActivated;
		DeleteLayer.Activated += HandlePintaCoreActionsLayersDeleteLayerActivated;
		DuplicateLayer.Activated += HandlePintaCoreActionsLayersDuplicateLayerActivated;
		MergeLayerDown.Activated += HandlePintaCoreActionsLayersMergeLayerDownActivated;
		MoveLayerDown.Activated += HandlePintaCoreActionsLayersMoveLayerDownActivated;
		MoveLayerUp.Activated += HandlePintaCoreActionsLayersMoveLayerUpActivated;
		MoveLayerToTop.Activated += (_, _) => MoveCurrentLayer (MoveLayerToTop, TopLayerIndex);
		MoveLayerToBottom.Activated += (_, _) => MoveCurrentLayer (MoveLayerToBottom, 0);
		GoToTopLayer.Activated += (_, _) => GoToLayer (TopLayerIndex);
		GoToLayerAbove.Activated += (_, _) => GoToLayer (workspace.ActiveDocument.Layers.CurrentUserLayerIndex + 1);
		GoToLayerBelow.Activated += (_, _) => GoToLayer (workspace.ActiveDocument.Layers.CurrentUserLayerIndex - 1);
		GoToBottomLayer.Activated += (_, _) => GoToLayer (0);
		ToggleVisibility.Activated += HandleToggleVisibilityActivated;
		FlipHorizontal.Activated += HandlePintaCoreActionsLayersFlipHorizontalActivated;
		FlipVertical.Activated += HandlePintaCoreActionsLayersFlipVerticalActivated;
		Rotate180.Activated += HandlePintaCoreActionsLayersRotate180Activated;
		ImportFromFile.Activated += HandlePintaCoreActionsLayersImportFromFileActivated;

		workspace.LayerAdded += EnableOrDisableLayerActions;
		workspace.LayerRemoved += EnableOrDisableLayerActions;
		workspace.SelectedLayerChanged += EnableOrDisableLayerActions;
		workspace.ActiveDocumentChanged += EnableOrDisableLayerActions;

		EnableOrDisableLayerActions (null, EventArgs.Empty);
	}

	private void EnableOrDisableLayerActions (object? sender, EventArgs e)
	{
		DocumentLayers? layers = workspace.HasOpenDocuments ? workspace.ActiveDocument.Layers : null;

		bool hasSeveralLayers = layers is not null && layers.UserLayers.Count > 1;
		bool hasLayerBelow = layers is not null && layers.CurrentUserLayerIndex > 0;
		bool hasLayerAbove = layers is not null && layers.CurrentUserLayerIndex < layers.UserLayers.Count - 1;

		DeleteLayer.Sensitive = hasSeveralLayers;
		image.Flatten.Sensitive = hasSeveralLayers;

		MergeLayerDown.Sensitive = hasLayerBelow;
		MoveLayerDown.Sensitive = hasLayerBelow;
		MoveLayerToBottom.Sensitive = hasLayerBelow;
		GoToLayerBelow.Sensitive = hasLayerBelow;
		GoToBottomLayer.Sensitive = hasLayerBelow;

		MoveLayerUp.Sensitive = hasLayerAbove;
		MoveLayerToTop.Sensitive = hasLayerAbove;
		GoToLayerAbove.Sensitive = hasLayerAbove;
		GoToTopLayer.Sensitive = hasLayerAbove;

		ToggleVisibility.Sensitive = layers is not null;
	}

	private int TopLayerIndex => workspace.ActiveDocument.Layers.UserLayers.Count - 1;

	private void GoToLayer (int index)
	{
		Document doc = workspace.ActiveDocument;

		if (index < 0 || index >= doc.Layers.UserLayers.Count)
			return;

		tools.Commit ();

		doc.Layers.SetCurrentUserLayer (index);
	}

	private void MoveCurrentLayer (Command command, int newIndex)
	{
		MoveLayer (command.IconName!, command.Label, workspace.ActiveDocument.Layers.CurrentUserLayerIndex, newIndex);
	}

	/// <param name="oldIndex">The index of the layer that is dragged.</param>
	/// <param name="targetIndex">The index of the layer at the mouse pointer.</param>
	/// <param name="isAbove">Whether the layer is placed above or below the other one.</param>
	/// <returns>The index after the movement, which takes into account that the layer leaves its old position.</returns>
	public static int GetNewIndex (int oldIndex, int targetIndex, bool isAbove)
	{
		if (oldIndex == targetIndex)
			return oldIndex;

		int index = isAbove ? targetIndex + 1 : targetIndex;
		return oldIndex < index ? index - 1 : index;
	}

	/// <summary>
	/// Moves any layer of the active document to a different position, and makes it the current layer.
	/// </summary>
	/// <param name="newIndex">The index of the layer after the movement. The bottom layer has the index 0.</param>
	public void MoveLayer (int oldIndex, int newIndex)
	{
		MoveLayer (
			newIndex > oldIndex ? Resources.Icons.LayerMoveUp : Resources.Icons.LayerMoveDown,
			Translations.GetString ("Move Layer"),
			oldIndex,
			newIndex);
	}

	private void MoveLayer (string icon, string text, int oldIndex, int newIndex)
	{
		Document doc = workspace.ActiveDocument;

		tools.Commit ();

		if (oldIndex == newIndex)
			return;

		doc.Layers.MoveLayer (oldIndex, newIndex);
		doc.History.PushNewItem (new MoveLayerHistoryItem (icon, text, oldIndex, newIndex));
	}

	/// <summary>
	/// If the user presses the Ctrl key, the buttons move the layer to the top or to the bottom.
	/// The shortcut keys of the commands also contain the Alt key.
	/// </summary>
	private static bool IsControlClick ()
	{
		Gdk.ModifierType modifiers = Gdk.Display.GetDefault ()?.GetDefaultSeat ()?.GetKeyboard ()?.GetModifierState () ?? 0;
		return modifiers.IsControlPressed () && !modifiers.IsAltPressed ();
	}

	private void HandleToggleVisibilityActivated (object sender, EventArgs e)
	{
		Document doc = workspace.ActiveDocument;

		tools.Commit ();

		UserLayer layer = doc.Layers.CurrentUserLayer;

		doc.Layers.SetLayerVisibility (
			layer,
			visible: layer.Hidden,
			autoSelectVisibleLayer: preferences.AutoSelectVisibleLayer);
	}

	private Gtk.FileFilter CreateImagesFileFilter ()
	{
		Gtk.FileFilter imagesFilter = Gtk.FileFilter.New ();
		foreach (var format in image_formats.Formats) {
			if (!format.IsImportAvailable ()) continue;
			foreach (string ext in format.Extensions)
				imagesFilter.AddPattern ($"*.{ext}");
		}

		// On Unix-like systems, file extensions are often considered optional.
		// Files can often also be identified by their MIME types.
		// Windows does not understand MIME types natively.
		// Adding a MIME filter on Windows would break the native file picker and force a GTK file picker instead.
		if (SystemManager.GetOperatingSystem () != OS.Windows)
			foreach (var format in image_formats.Formats)
				foreach (var mime in format.Mimes)
					imagesFilter.AddMimeType (mime);

		imagesFilter.Name = Translations.GetString ("Image files");

		return imagesFilter;
	}

	private async void HandlePintaCoreActionsLayersImportFromFileActivated (object sender, EventArgs e)
	{
		Document doc = workspace.ActiveDocument;

		tools.Commit ();

		// Add image files filter
		using Gtk.FileFilter imagesFilter = CreateImagesFileFilter ();

		using Gio.ListStore fileFilters = Gio.ListStore.New (Gtk.FileFilter.GetGType ());
		fileFilters.Append (imagesFilter);

		using Gtk.FileDialog fileDialog = Gtk.FileDialog.New ();
		fileDialog.SetTitle (Translations.GetString ("Open Image File"));
		fileDialog.SetFilters (fileFilters);
		if (recent_files.GetDialogDirectory () is Gio.File dir && dir.QueryExists (null))
			fileDialog.SetInitialFolder (dir);

		Gio.File? choice = await fileDialog.OpenFileAsync (chrome.MainWindow);

		if (choice is null) return;

		Gio.File? directory = choice.GetParent ();

		if (directory is not null)
			recent_files.LastDialogDirectory = directory;

		// Open the image and add it to the layers
		UserLayer layer = doc.Layers.AddNewLayer (choice.GetDisplayName ());

		using (Gio.FileInputStream fs = choice.Read (null)) {
			try {
				using GdkPixbuf.Pixbuf bg = GdkPixbuf.Pixbuf.NewFromStream (fs, cancellable: null)!; // NRT: only nullable when an error is thrown
				using Cairo.Context context = new (layer.Surface);
				context.DrawPixbuf (bg, PointD.Zero);
			} finally {
				fs.Close (null);
			}
		}

		AddLayerHistoryItem hist = new (
			Resources.Icons.LayerImport,
			Translations.GetString ("Import From File"),
			doc.Layers.IndexOf (layer));

		// --- Changes to document go after everything else is completed successfully

		doc.Layers.SetCurrentUserLayer (layer);
		doc.History.PushNewItem (hist);
		doc.Workspace.Invalidate ();
	}

	private void HandlePintaCoreActionsLayersRotate180Activated (object sender, EventArgs e)
	{
		Document doc = workspace.ActiveDocument;

		tools.Commit ();

		doc.Layers.CurrentUserLayer.Rotate180 ();
		doc.Workspace.Invalidate ();
		doc.History.PushNewItem (new InvertHistoryItem (InvertType.RotateLayer180, doc.Layers.CurrentUserLayerIndex));
	}

	private void HandlePintaCoreActionsLayersFlipVerticalActivated (object sender, EventArgs e)
	{
		Document doc = workspace.ActiveDocument;

		tools.Commit ();

		doc.Layers.CurrentUserLayer.FlipVertical ();
		doc.Workspace.Invalidate ();
		doc.History.PushNewItem (new InvertHistoryItem (InvertType.FlipLayerVertical, doc.Layers.CurrentUserLayerIndex));
	}

	private void HandlePintaCoreActionsLayersFlipHorizontalActivated (object sender, EventArgs e)
	{
		Document doc = workspace.ActiveDocument;

		tools.Commit ();

		doc.Layers.CurrentUserLayer.FlipHorizontal ();
		doc.Workspace.Invalidate ();
		doc.History.PushNewItem (new InvertHistoryItem (InvertType.FlipLayerHorizontal, doc.Layers.CurrentUserLayerIndex));
	}

	private void HandlePintaCoreActionsLayersMoveLayerUpActivated (object sender, EventArgs e)
	{
		if (IsControlClick ()) {
			MoveLayerToTop.Activate ();
			return;
		}

		Document doc = workspace.ActiveDocument;

		tools.Commit ();

		SwapLayersHistoryItem hist = new (
			Resources.Icons.LayerMoveUp,
			Translations.GetString ("Move Layer Up"),
			doc.Layers.CurrentUserLayerIndex,
			doc.Layers.CurrentUserLayerIndex + 1);

		doc.Layers.MoveCurrentLayerUp ();
		doc.History.PushNewItem (hist);
	}

	private void HandlePintaCoreActionsLayersMoveLayerDownActivated (object sender, EventArgs e)
	{
		if (IsControlClick ()) {
			MoveLayerToBottom.Activate ();
			return;
		}

		Document doc = workspace.ActiveDocument;

		tools.Commit ();

		SwapLayersHistoryItem hist = new (
			Resources.Icons.LayerMoveDown,
			Translations.GetString ("Move Layer Down"),
			doc.Layers.CurrentUserLayerIndex,
			doc.Layers.CurrentUserLayerIndex - 1);

		doc.Layers.MoveCurrentLayerDown ();
		doc.History.PushNewItem (hist);
	}

	private void HandlePintaCoreActionsLayersMergeLayerDownActivated (object sender, EventArgs e)
	{
		Document doc = workspace.ActiveDocument;

		tools.Commit ();

		int bottomLayerIndex = doc.Layers.CurrentUserLayerIndex - 1;
		Cairo.ImageSurface oldBottomSurface = doc.Layers.UserLayers[bottomLayerIndex].Surface.Clone ();

		CompoundHistoryItem hist = new (
			Resources.Icons.LayerMergeDown,
			Translations.GetString ("Merge Layer Down"));

		DeleteLayerHistoryItem h1 = new (
			string.Empty,
			string.Empty,
			doc.Layers.CurrentUserLayer,
			doc.Layers.CurrentUserLayerIndex);

		doc.Layers.MergeCurrentLayerDown ();

		SimpleHistoryItem h2 = new (
			string.Empty,
			string.Empty,
			oldBottomSurface,
			bottomLayerIndex);
		hist.Push (h1);
		hist.Push (h2);

		doc.History.PushNewItem (hist);
	}

	private void HandlePintaCoreActionsLayersDuplicateLayerActivated (object sender, EventArgs e)
	{
		Document doc = workspace.ActiveDocument;

		tools.Commit ();

		UserLayer l = doc.Layers.DuplicateCurrentLayer ();

		// Make new layer the current layer
		doc.Layers.SetCurrentUserLayer (l);

		AddLayerHistoryItem hist = new (
			Resources.Icons.LayerDuplicate,
			Translations.GetString ("Duplicate Layer"),
			doc.Layers.IndexOf (l));
		doc.History.PushNewItem (hist);
	}

	private void HandlePintaCoreActionsLayersDeleteLayerActivated (object sender, EventArgs e)
	{
		Document doc = workspace.ActiveDocument;

		tools.Commit ();

		DeleteLayerHistoryItem hist = new (
			Resources.Icons.LayerDelete,
			Translations.GetString ("Delete Layer"),
			doc.Layers.CurrentUserLayer,
			doc.Layers.CurrentUserLayerIndex);

		doc.Layers.DeleteLayer (doc.Layers.CurrentUserLayerIndex);

		doc.History.PushNewItem (hist);
	}

	private void HandlePintaCoreActionsLayersAddNewLayerActivated (object sender, EventArgs e)
	{
		Document doc = workspace.ActiveDocument;
		tools.Commit ();

		UserLayer l = doc.Layers.AddNewLayer (string.Empty);

		// Make new layer the current layer
		doc.Layers.SetCurrentUserLayer (l);

		AddLayerHistoryItem hist = new (
			Resources.Icons.LayerNew,
			Translations.GetString ("Add New Layer"),
			doc.Layers.IndexOf (l));
		doc.History.PushNewItem (hist);
	}
}
