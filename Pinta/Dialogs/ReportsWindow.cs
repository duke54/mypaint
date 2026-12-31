using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Pinta.Core;

namespace Pinta;

/// <summary>
/// The window for new feature requests or bug reports. The left side contains the list of all entries,
/// the right side shows the fields of the selected one. The window doesn't block the main window,
/// so that a bug can be repeated while it is described.
/// </summary>
internal sealed class ReportsWindow
{
	private const uint SAVE_DELAY = 1000; // Milliseconds
	private const int THUMBNAIL_SIZE = 150;

	private readonly ReportKind kind;
	private readonly ReportStore store;
	private readonly ChromeManager chrome;
	private readonly EffectsManager effects;
	private readonly SettingsManager settings;
	private readonly SystemManager system;
	private readonly ToolManager tools;
	private readonly WorkspaceManager workspace;

	private readonly Adw.Window window;
	private readonly Gtk.ListBox list;
	private readonly Gtk.ScrolledWindow form_scroll;
	private readonly Gtk.Label status;
	private readonly Gtk.Button add_button;
	private readonly Gtk.Button delete_button;
	private readonly Gtk.CheckButton done_button;

	private Report current;
	private Gtk.TextView? error_view;
	private Gtk.FlowBox? image_box;
	private bool is_updating;
	private uint save_timer;

	internal event EventHandler? Closed;

	internal ReportsWindow (
		ReportKind kind,
		ReportStore store,
		ChromeManager chrome,
		EffectsManager effects,
		SettingsManager settings,
		SystemManager system,
		ToolManager tools,
		WorkspaceManager workspace)
	{
		this.kind = kind;
		this.store = store;
		this.chrome = chrome;
		this.effects = effects;
		this.settings = settings;
		this.system = system;
		this.tools = tools;
		this.workspace = workspace;

		current = GetDraft ();

		list = Gtk.ListBox.New ();
		list.SelectionMode = Gtk.SelectionMode.Browse;
		list.AddCssClass ("navigation-sidebar");
		list.OnRowSelected += (_, args) => HandleRowSelected (args.Row);

		Gtk.ScrolledWindow listScroll = Gtk.ScrolledWindow.New ();
		listScroll.HscrollbarPolicy = Gtk.PolicyType.Never;
		listScroll.WidthRequest = 270;
		listScroll.Vexpand = true;
		listScroll.SetChild (list);

		form_scroll = Gtk.ScrolledWindow.New ();
		form_scroll.HscrollbarPolicy = Gtk.PolicyType.Never;
		form_scroll.Hexpand = true;
		form_scroll.Vexpand = true;

		Gtk.Box content = Gtk.Box.New (Gtk.Orientation.Horizontal, 0);
		content.Append (listScroll);
		content.Append (Gtk.Separator.New (Gtk.Orientation.Vertical));
		content.Append (form_scroll);

		// --- Buttons

		delete_button = Gtk.Button.NewWithLabel (Translations.GetString ("Delete"));
		delete_button.OnClicked += (_, _) => DeleteCurrent ();

		done_button = Gtk.CheckButton.NewWithLabel (kind == ReportKind.Bug ? Translations.GetString ("Fixed") : Translations.GetString ("Added"));
		done_button.TooltipText = Translations.GetString ("Finished entries stay in the list, but they are not exported.");
		done_button.OnToggled += (_, _) => {
			if (is_updating)
				return;
			current.IsDone = done_button.Active;
			HandleChanged ();
		};

		status = Gtk.Label.New (string.Empty);
		status.Hexpand = true;
		status.Xalign = 1;
		status.Ellipsize = Pango.EllipsizeMode.End;
		status.AddCssClass ("dim-label");

		Gtk.Button exportButton = Gtk.Button.NewWithLabel (Translations.GetString ("Export or Send..."));
		exportButton.OnClicked += (_, _) => ShowExport ();

		add_button = Gtk.Button.NewWithLabel (Translations.GetString ("Add to List"));
		add_button.AddCssClass ("suggested-action");
		add_button.OnClicked += (_, _) => AddCurrent ();

		Gtk.Box buttons = Gtk.Box.New (Gtk.Orientation.Horizontal, 8);
		buttons.SetAllMargins (8);
		buttons.Append (delete_button);
		buttons.Append (done_button);
		buttons.Append (status);
		buttons.Append (exportButton);
		buttons.Append (add_button);

		// --- Window

		Adw.ToolbarView layout = Adw.ToolbarView.New ();
		layout.AddTopBar (Adw.HeaderBar.New ());
		layout.SetContent (content);
		layout.AddBottomBar (buttons);
		layout.BottomBarStyle = Adw.ToolbarStyle.RaisedBorder;

		window = Adw.Window.New ();
		window.Title = kind == ReportKind.Bug ? Translations.GetString ("Report Bug") : Translations.GetString ("New Feature Request");
		window.TransientFor = chrome.MainWindow;
		window.DefaultWidth = 960;
		window.DefaultHeight = 720;
		window.SetContent (layout);
		window.OnCloseRequest += (_, _) => {
			Save ();
			Closed?.Invoke (this, EventArgs.Empty);
			return false;
		};

		UpdateList ();
	}

	internal void Present () => window.Present ();

	/// <summary>
	/// Adds an error message to the new report.
	/// </summary>
	internal void SetError (string error)
	{
		Report draft = GetDraft ();

		if (!draft.ErrorMessages.Contains (error))
			draft.ErrorMessages = (draft.ErrorMessages.Trim () + "\n\n" + error).Trim ();

		// The last actions explain how this error occurred.
		draft.RecentActions = ActivityLog.GetText ();

		current = draft;
		UpdateList ();
	}

	/// <summary>
	/// Returns the report that is not a part of the list yet.
	/// </summary>
	private Report GetDraft ()
	{
		Report result = store.GetDraft (kind);

		if (result.IsEmpty) {
			result.SystemDescription = DescribeSystem ();
			if (kind == ReportKind.Bug)
				result.RecentActions = ActivityLog.GetText ();
		}

		return result;
	}

	#region List

	private IEnumerable<Report> GetListedReports ()
		=> store.Reports.Where (report => report.Kind == kind && !report.IsDraft).Reverse ();

	private void UpdateList ()
	{
		is_updating = true;

		while (list.GetRowAtIndex (0) is Gtk.ListBoxRow row)
			list.Remove (row);

		Report draft = GetDraft ();
		AppendRow (draft);

		foreach (Report report in GetListedReports ())
			AppendRow (report);

		is_updating = false;

		// This also shows the fields.
		int index = 1 + GetListedReports ().ToList ().IndexOf (current);
		list.SelectRow (list.GetRowAtIndex (index));

		void AppendRow (Report report)
		{
			Gtk.Label title = Gtk.Label.New (string.Empty);
			title.Xalign = 0;
			title.Ellipsize = Pango.EllipsizeMode.End;

			Gtk.Label details = Gtk.Label.New (string.Empty);
			details.Xalign = 0;
			details.Ellipsize = Pango.EllipsizeMode.End;
			details.AddCssClass ("dim-label");
			details.AddCssClass ("caption");

			Gtk.Box box = Gtk.Box.New (Gtk.Orientation.Vertical, 2);
			box.MarginTop = box.MarginBottom = 6;
			box.Append (title);
			box.Append (details);
			list.Append (box);

			UpdateRow (report, title, details);
		}
	}

	private void UpdateRow (Report report, Gtk.Label title, Gtk.Label details)
	{
		if (report.IsDraft) {
			title.SetText (kind == ReportKind.Bug ? Translations.GetString ("+ New Bug Report") : Translations.GetString ("+ New Feature Request"));
			details.SetText (report.IsEmpty ? Translations.GetString ("Empty") : Translations.GetString ("Not added to the list yet"));
			return;
		}

		title.SetText (string.IsNullOrWhiteSpace (report.Title) ? Translations.GetString ("Without a title") : report.Title);

		string date = report.Created.ToLocalTime ().ToString ("g", CultureInfo.CurrentCulture);
		string state =
			report.IsDone ? (kind == ReportKind.Bug ? Translations.GetString ("fixed") : Translations.GetString ("added"))
			: report.Sent is null ? Translations.GetString ("open")
			: report.Changed > report.Sent ? Translations.GetString ("changed since it was sent")
			: Translations.GetString ("sent");
		details.SetText ($"{date}, {state}");
	}

	private void UpdateCurrentRow ()
	{
		if (list.GetSelectedRow ()?.GetChild () is Gtk.Box box && box.GetFirstChild () is Gtk.Label title && box.GetLastChild () is Gtk.Label details)
			UpdateRow (current, title, details);
	}

	private void HandleRowSelected (Gtk.ListBoxRow? row)
	{
		if (is_updating || row is null)
			return;

		int index = row.GetIndex ();
		current = index == 0 ? GetDraft () : GetListedReports ().ElementAt (index - 1);
		ShowCurrent ();
	}

	#endregion

	#region Changes

	/// <summary>
	/// Stores the current report a moment later, together with the following changes.
	/// </summary>
	private void HandleChanged ()
	{
		if (is_updating)
			return;

		current.Changed = DateTime.UtcNow;
		UpdateCurrentRow ();
		UpdateButtons ();

		if (save_timer != 0)
			return;

		save_timer = GLib.Functions.TimeoutAdd (GLib.Constants.PRIORITY_DEFAULT, SAVE_DELAY, () => {
			save_timer = 0;
			Save ();
			return false;
		});
	}

	private void Save ()
	{
		if (save_timer != 0) {
			GLib.Functions.SourceRemove (save_timer);
			save_timer = 0;
		}

		try {
			store.Save ();
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			ShowFailure (Translations.GetString ("The list could not be saved"), e);
		}
	}

	private void ShowFailure (string message, Exception exception)
		=> _ = chrome.ShowMessageDialog (window, message, exception.Message);

	private void AddCurrent ()
	{
		current.IsDraft = false;
		Save ();
		UpdateList ();
	}

	private async void DeleteCurrent ()
	{
		using Adw.MessageDialog dialog = Adw.MessageDialog.New (
			window,
			Translations.GetString ("Delete this entry?"),
			Translations.GetString ("The texts and images of the entry are deleted permanently."));

		const string CANCEL = "cancel";
		const string DELETE = "delete";
		dialog.AddResponse (CANCEL, Translations.GetString ("_Cancel"));
		dialog.AddResponse (DELETE, Translations.GetString ("_Delete"));
		dialog.SetResponseAppearance (DELETE, Adw.ResponseAppearance.Destructive);
		dialog.CloseResponse = CANCEL;
		dialog.DefaultResponse = CANCEL;

		Report report = current;

		if (await dialog.RunAsync () != DELETE)
			return;

		store.Remove (report);
		current = GetDraft ();
		UpdateList ();
	}

	private void ShowExport ()
	{
		Save ();
		ReportExportDialog dialog = new (window, kind, store, settings, system);
		dialog.Sent += (_, _) => UpdateList ();
		dialog.Present ();
	}

	#endregion

	#region Form

	private void UpdateButtons ()
	{
		add_button.Visible = current.IsDraft;
		add_button.Sensitive = current.IsComplete;
		done_button.Visible = !current.IsDraft;
		delete_button.Sensitive = !current.IsDraft || !current.IsEmpty;

		status.SetText (
			!current.IsDraft ? Translations.GetString ("All changes are saved automatically.")
			: current.IsComplete ? string.Empty
			: Translations.GetString ("The fields with * are needed."));
	}

	private void ShowCurrent ()
	{
		is_updating = true;

		Gtk.Box form = Gtk.Box.New (Gtk.Orientation.Vertical, 14);
		form.SetAllMargins (16);

		if (kind == ReportKind.Bug)
			CreateBugFields (form);
		else
			CreateFeatureFields (form);

		form_scroll.SetChild (form);
		done_button.Active = current.IsDone;
		UpdateButtons ();

		is_updating = false;
	}

	private void CreateFeatureFields (Gtk.Box form)
	{
		Report report = current;

		AppendField (
			form,
			Translations.GetString ("Title *"),
			Translations.GetString ("A short name of the feature, for example \"Rounded corners for the Rectangle Select tool\""),
			CreateEntry (report.Title, value => report.Title = value));

		AppendField (
			form,
			Translations.GetString ("Description *"),
			Translations.GetString ("How the feature works, step by step: which command or tool starts it, which options it has, and what the result looks like."),
			CreateTextView (report.Description, 130, value => report.Description = value));

		AppendField (
			form,
			Translations.GetString ("Purpose"),
			Translations.GetString ("What the feature makes possible or easier. This helps to choose the best solution."),
			CreateTextView (report.Purpose, 60, value => report.Purpose = value));

		AppendField (
			form,
			Translations.GetString ("Location"),
			Translations.GetString ("The menu, window or tool where the feature belongs, or an existing feature that it extends."),
			CreateAreaPicker (report.Location, value => report.Location = value));

		AppendField (
			form,
			Translations.GetString ("Similar feature in another application"),
			Translations.GetString ("The name of the application or plugin and of the feature, or a link."),
			CreateEntry (report.Example, value => report.Example = value));

		AppendField (
			form,
			Translations.GetString ("Priority"),
			null,
			CreateChoice (
				[Translations.GetString ("Low"), Translations.GetString ("Normal"), Translations.GetString ("High")],
				(int) report.Priority,
				index => report.Priority = (ReportPriority) index));

		AppendImages (form, Translations.GetString ("Images"), Translations.GetString ("Sketches, examples, or a screenshot that shows where the feature belongs."));
	}

	private void CreateBugFields (Gtk.Box form)
	{
		Report report = current;

		AppendField (
			form,
			Translations.GetString ("Title *"),
			Translations.GetString ("The bug in one sentence, for example \"The text disappears after Ctrl+Z\""),
			CreateEntry (report.Title, value => report.Title = value));

		AppendField (
			form,
			Translations.GetString ("Tool or feature in use when the bug occurred"),
			null,
			CreateAreaPicker (report.Area, value => report.Area = value));

		AppendField (
			form,
			Translations.GetString ("Context and description *"),
			Translations.GetString (
				"Helpful information:\n" +
				"• What was the goal, and what happened instead?\n" +
				"• What was done in the last minute before, also with other tools or layers?\n" +
				"• Which image was open: a new or an opened one, its size, the number of layers, an active selection?\n" +
				"• Which options were set, and was the mouse, a pen, the touchscreen or the keyboard used?\n" +
				"• Did it work in an earlier version?"),
			CreateTextView (report.Description, 130, value => report.Description = value));

		AppendField (
			form,
			Translations.GetString ("Steps to repeat the bug"),
			Translations.GetString ("One step per line, beginning with a new image if possible."),
			CreateTextView (report.Steps, 80, value => report.Steps = value));

		AppendField (
			form,
			Translations.GetString ("Expected behavior"),
			null,
			CreateTextView (report.Expected, 50, value => report.Expected = value));

		AppendField (
			form,
			Translations.GetString ("Frequency"),
			null,
			CreateChoice (
				[Translations.GetString ("Unknown"), Translations.GetString ("Every time"), Translations.GetString ("Sometimes"), Translations.GetString ("Only once")],
				(int) report.Frequency,
				index => report.Frequency = (BugFrequency) index));

		AppendField (
			form,
			Translations.GetString ("Severity"),
			null,
			CreateChoice (
				[
					Translations.GetString ("The application ends, or work is lost"),
					Translations.GetString ("A function can't be used"),
					Translations.GetString ("A function has a wrong result"),
					Translations.GetString ("Something looks wrong"),
				],
				(int) report.Severity,
				index => report.Severity = (BugSeverity) index));

		// --- Error messages

		Gtk.Widget errors = CreateTextView (report.ErrorMessages, 90, value => report.ErrorMessages = value, isMonospace: true);
		error_view = (Gtk.TextView) ((Gtk.ScrolledWindow) errors).GetChild ()!;

		AppendField (
			form,
			Translations.GetString ("Error messages"),
			Translations.GetString ("The complete text, including the part below \"Details\" in the error window."),
			errors);

		Gtk.Button insertError = Gtk.Button.NewWithLabel (Translations.GetString ("Insert the Last Error Message"));
		insertError.Halign = Gtk.Align.Start;
		insertError.Sensitive = ActivityLog.LastError is not null;
		insertError.OnClicked += (_, _) => {
			string text = $"{report.ErrorMessages.Trim ()}\n\n{ActivityLog.LastError}".Trim ();
			error_view.Buffer!.SetText (text, -1);
		};
		form.Append (insertError);

		// ---

		AppendImages (form, Translations.GetString ("Screenshots"), Translations.GetString ("The whole window is often more helpful than a small part of it."));

		// --- Automatic information

		Gtk.Box automatic = Gtk.Box.New (Gtk.Orientation.Vertical, 14);
		automatic.MarginTop = 8;

		AppendField (
			automatic,
			Translations.GetString ("Last actions"),
			Translations.GetString ("Recorded automatically, without the names of files. The text can be changed."),
			CreateTextView (report.RecentActions, 140, value => report.RecentActions = value, isMonospace: true));

		AppendField (
			automatic,
			Translations.GetString ("System"),
			null,
			CreateTextView (report.SystemDescription, 110, value => report.SystemDescription = value, isMonospace: true));

		Gtk.Expander expander = Gtk.Expander.New (Translations.GetString ("Information that is added automatically"));
		expander.SetChild (automatic);
		form.Append (expander);
	}

	private static void AppendField (Gtk.Box form, string title, string? explanation, Gtk.Widget field)
	{
		Gtk.Box box = Gtk.Box.New (Gtk.Orientation.Vertical, 4);

		Gtk.Label label = Gtk.Label.New (title);
		label.Xalign = 0;
		label.AddCssClass ("heading");
		label.MnemonicWidget = field;
		box.Append (label);

		if (explanation is not null) {
			Gtk.Label text = Gtk.Label.New (explanation);
			text.Xalign = 0;
			text.Wrap = true;
			text.AddCssClass ("dim-label");
			box.Append (text);
		}

		box.Append (field);
		form.Append (box);
	}

	private Gtk.Entry CreateEntry (string value, Action<string> setter)
	{
		Gtk.Entry entry = Gtk.Entry.New ();
		entry.SetText (value);
		entry.OnChanged += (_, _) => {
			setter (entry.GetText ());
			HandleChanged ();
		};
		return entry;
	}

	private Gtk.ScrolledWindow CreateTextView (string value, int height, Action<string> setter, bool isMonospace = false)
	{
		Gtk.TextView view = Gtk.TextView.New ();
		view.WrapMode = Gtk.WrapMode.WordChar;
		view.AcceptsTab = false;
		view.Monospace = isMonospace;
		view.TopMargin = view.BottomMargin = view.LeftMargin = view.RightMargin = 6;

		Gtk.TextBuffer buffer = view.Buffer!;
		buffer.SetText (value, -1);
		buffer.OnChanged += (_, _) => {
			buffer.GetBounds (out Gtk.TextIter start, out Gtk.TextIter end);
			setter (buffer.GetText (start, end, includeHiddenChars: false));
			HandleChanged ();
		};

		Gtk.ScrolledWindow scroll = Gtk.ScrolledWindow.New ();
		scroll.HscrollbarPolicy = Gtk.PolicyType.Never;
		scroll.PropagateNaturalHeight = true;
		scroll.MinContentHeight = height;
		scroll.MaxContentHeight = 2 * height;
		scroll.HasFrame = true;
		scroll.SetChild (view);
		return scroll;
	}

	private Gtk.DropDown CreateChoice (string[] choices, int selected, Action<int> setter)
	{
		Gtk.DropDown result = Gtk.DropDown.NewFromStrings (choices);
		result.Halign = Gtk.Align.Start;
		result.Selected = (uint) selected;
		Gtk.DropDown.SelectedPropertyDefinition.Notify (result, (_, _) => {
			setter ((int) result.Selected);
			HandleChanged ();
		});
		return result;
	}

	private SearchPicker CreateAreaPicker (string value, Action<string> setter)
	{
		string windows = Translations.GetString ("Windows");
		string menus = Translations.GetString ("Menus");

		List<string> areas = [
			Translations.GetString ("Several, or something else (please describe it below)"),
			.. tools.Select (tool => $"{Translations.GetString ("Tools")} > {tool.Name}"),
			.. new[] {
				Translations.GetString ("Canvas, zooming and scrolling"),
				Translations.GetString ("Selection, moving and copying"),
				Translations.GetString ("Opening files"),
				Translations.GetString ("Saving files"),
				Translations.GetString ("Undo and redo"),
			},
			.. new[] {
				Translations.GetString ("Colors"),
				Translations.GetString ("Tools"),
				Translations.GetString ("Layers"),
				Translations.GetString ("History"),
				Translations.GetString ("Settings"),
				Translations.GetString ("Report Bug"),
			}.Select (name => $"{windows} > {name}"),
			.. new[] {
				Translations.GetString ("File"),
				Translations.GetString ("Edit"),
				Translations.GetString ("View"),
				Translations.GetString ("Image"),
				Translations.GetString ("Layers"),
			}.Select (name => $"{menus} > {name}"),
			.. effects.GetMenuPaths (),
		];

		SearchPicker result = new (areas, Translations.GetString ("Please choose"));
		result.Halign = Gtk.Align.Start;
		result.WidthRequest = 420;
		result.SelectedItem = value;
		result.SelectedItemChanged += (_, _) => {
			setter (result.SelectedItem);
			HandleChanged ();
		};
		return result;
	}

	#endregion

	#region Images

	private void AppendImages (Gtk.Box form, string title, string explanation)
	{
		image_box = Gtk.FlowBox.New ();
		image_box.SelectionMode = Gtk.SelectionMode.None;
		image_box.ColumnSpacing = image_box.RowSpacing = 8;
		image_box.MaxChildrenPerLine = 6;
		image_box.Homogeneous = false;

		foreach (string image in current.Images)
			ShowImage (image);

		Gtk.Button files = Gtk.Button.NewWithLabel (Translations.GetString ("Add Files..."));
		files.OnClicked += (_, _) => AddFiles ();

		Gtk.Button clipboard = Gtk.Button.NewWithLabel (Translations.GetString ("Paste"));
		clipboard.TooltipText = Translations.GetString ("Adds the image from the clipboard");
		clipboard.OnClicked += (_, _) => AddClipboard ();

		Gtk.Button screenshot = Gtk.Button.NewWithLabel (Translations.GetString ("Screenshot of the Main Window"));
		screenshot.OnClicked += (_, _) => AddScreenshot ();

		Gtk.Box buttons = Gtk.Box.New (Gtk.Orientation.Horizontal, 8);
		buttons.Append (files);
		buttons.Append (clipboard);
		buttons.Append (screenshot);

		Gtk.Box box = Gtk.Box.New (Gtk.Orientation.Vertical, 8);
		box.Append (buttons);
		box.Append (image_box);

		// Files can also be dropped here.
		Gtk.DropTarget target = Gtk.DropTarget.New (Gdk.FileList.GetGType (), Gdk.DragAction.Copy);
		target.OnDrop += (_, args) => {
			if (args.Value.GetBoxed (Gdk.FileList.GetGType ()) is not Gdk.FileList dropped)
				return false;
			AddFiles (dropped.GetFilesHelper ());
			return true;
		};
		form.AddController (target);

		AppendField (form, title, explanation, box);
	}

	private void ShowImage (string image)
	{
		Report report = current;
		Gtk.FlowBox box = image_box!;

		Gtk.Picture picture = Gtk.Picture.NewForFilename (store.GetImagePath (image));
		picture.SetSizeRequest (THUMBNAIL_SIZE, THUMBNAIL_SIZE);
		picture.CanShrink = true;

		Gtk.Button remove = Gtk.Button.NewFromIconName (Resources.StandardIcons.WindowClose);
		remove.TooltipText = Translations.GetString ("Remove this image");
		remove.Halign = Gtk.Align.End;
		remove.Valign = Gtk.Align.Start;
		remove.AddCssClass ("osd");
		remove.AddCssClass ("circular");

		Gtk.Overlay overlay = Gtk.Overlay.New ();
		overlay.SetChild (picture);
		overlay.AddOverlay (remove);
		overlay.Halign = Gtk.Align.Start;
		box.Append (overlay);

		remove.OnClicked += (_, _) => {
			store.RemoveImage (report, image);
			box.Remove (overlay.GetParent ()!);
			HandleChanged ();
		};
	}

	private void AddImage (Gdk.Texture texture)
	{
		try {
			using GLib.Bytes png = texture.SaveToPngBytes ();
			ShowImage (store.AddImage (current, png.GetRegionSpan<byte> (0, png.GetSize ())));
			HandleChanged ();
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			ShowFailure (Translations.GetString ("The image could not be added"), e);
		}
	}

	private async void AddFiles ()
	{
		using Gtk.FileFilter filter = Gtk.FileFilter.New ();
		filter.Name = Translations.GetString ("Image files");
		filter.AddPixbufFormats ();

		using Gio.ListStore filters = Gio.ListStore.New (Gtk.FileFilter.GetGType ());
		filters.Append (filter);

		using Gtk.FileDialog dialog = Gtk.FileDialog.New ();
		dialog.Title = Translations.GetString ("Add Images");
		dialog.SetFilters (filters);
		dialog.Modal = true;

		if (await dialog.OpenFilesAsync (window) is IReadOnlyList<Gio.File> files)
			AddFiles (files);
	}

	private void AddFiles (IEnumerable<Gio.File> files)
	{
		foreach (Gio.File file in files) {
			try {
				AddImage (Gdk.Texture.NewFromFile (file));
			} catch (GLib.GException e) {
				ShowFailure (Translations.GetString ("The image could not be opened"), e);
			}
		}
	}

	private async void AddClipboard ()
	{
		if (await GdkExtensions.GetDefaultClipboard ().ReadTextureAsync () is Gdk.Texture texture)
			AddImage (texture);
		else
			_ = chrome.ShowMessageDialog (window, Translations.GetString ("Image cannot be pasted"), Translations.GetString ("The clipboard does not contain an image."));
	}

	private void AddScreenshot ()
	{
		if (chrome.MainWindow.CreateScreenshot () is Gdk.Texture texture)
			AddImage (texture);
	}

	#endregion

	/// <summary>
	/// Collects the technical information that is often needed to find the cause of a bug.
	/// </summary>
	private string DescribeSystem ()
	{
		StringBuilder result = new ();
		result.AppendLine ($"{PintaCore.ApplicationName} {PintaCore.ProductVersion}");
		result.AppendLine ($"System: {GetSystemName ()}, {RuntimeInformation.OSArchitecture}, {Environment.ProcessorCount} processors, {GC.GetGCMemoryInfo ().TotalAvailableMemoryBytes >> 20} MB memory");
		result.AppendLine ($"Session: {Environment.GetEnvironmentVariable ("XDG_CURRENT_DESKTOP") ?? "unknown"}, {Gdk.Display.GetDefault ()?.GetType ().Name ?? "no display"}, language {(CultureInfo.CurrentUICulture.Name.Length > 0 ? CultureInfo.CurrentUICulture.Name : "default")}");
		result.AppendLine ($"GTK {Gtk.Functions.GetMajorVersion ()}.{Gtk.Functions.GetMinorVersion ()}.{Gtk.Functions.GetMicroVersion ()}, {RuntimeInformation.FrameworkDescription}");
		result.AppendLine ($"Window: {chrome.MainWindow.GetWidth ()} x {chrome.MainWindow.GetHeight ()}, scale factor {chrome.MainWindow.GetScaleFactor ()}");
		result.AppendLine ($"Current tool: {tools.CurrentTool?.Name ?? "none"}");

		if (workspace.ActiveDocumentOrDefault is Document document) {
			result.AppendLine ($"Image: {document.ImageSize.Width} x {document.ImageSize.Height}, {document.Layers.Count ()} layers, layer {document.Layers.CurrentUserLayerIndex + 1} selected, zoom {document.Workspace.Scale:0.##}");
			result.AppendLine ($"Open images: {workspace.OpenDocuments.Count}, selection {(document.Selection.Visible ? "active" : "not active")}");
		}

		return result.ToString ().Trim ();
	}

	private static string GetSystemName ()
	{
		// Inside of a Flatpak package, the usual file describes the runtime of the package.
		foreach (string path in (string[]) ["/run/host/os-release", "/etc/os-release"]) {

			if (!File.Exists (path))
				continue;

			const string KEY = "PRETTY_NAME=";
			if (File.ReadLines (path).FirstOrDefault (line => line.StartsWith (KEY)) is string line)
				return line[KEY.Length..].Trim ('"');
		}

		return RuntimeInformation.OSDescription;
	}
}
