using System;
using System.Collections.Generic;
using System.Linq;
using Pinta.Core;

namespace Pinta.Actions;

/// <summary>
/// Shows the files that were used recently in the File menu, and opens them.
/// </summary>
internal sealed class OpenRecentAction : IActionHandler
{
	private readonly FileActions file;
	private readonly ChromeManager chrome;
	private readonly WorkspaceManager workspace;
	private readonly RecentFileManager recent_files;
	private readonly RecentThumbnails thumbnails;

	internal OpenRecentAction (
		FileActions file,
		ChromeManager chrome,
		WorkspaceManager workspace,
		RecentFileManager recentFiles,
		RecentThumbnails thumbnails)
	{
		this.thumbnails = thumbnails;
		this.file = file;
		this.chrome = chrome;
		this.workspace = workspace;
		recent_files = recentFiles;
	}

	void IActionHandler.Initialize ()
	{
		file.OpenRecent.OnActivate += OpenRecentActivated;
		file.ClearRecentFiles.Activated += ClearActivated;
		recent_files.FilesChanged += FilesChanged;
		UpdateMenu ();
	}

	void IActionHandler.Uninitialize ()
	{
		file.OpenRecent.OnActivate -= OpenRecentActivated;
		file.ClearRecentFiles.Activated -= ClearActivated;
		recent_files.FilesChanged -= FilesChanged;
	}

	private async void OpenRecentActivated (Gio.SimpleAction action, Gio.SimpleAction.ActivateSignalArgs args)
	{
		string uri = args.Parameter!.GetString (out nuint _);
		Gio.File recentFile = Gio.FileHelper.NewForUri (uri);

		if (!recentFile.QueryExists (null)) {
			recent_files.RemoveUri (uri);
			await chrome.ShowMessageDialog (
				chrome.MainWindow,
				Translations.GetString ("File not found"),
				Translations.GetString ("The file has been moved or deleted: {0}", recentFile.GetParseName ()));
			return;
		}

		if (workspace.OpenFile (recentFile))
			recent_files.AddFile (recentFile);
		else
			recent_files.RemoveUri (uri); // An error message has been shown already
	}

	private async void ClearActivated (object sender, EventArgs e)
	{
		const string cancelResponse = "cancel";
		const string clearResponse = "clear";

		using Adw.MessageDialog dialog = Adw.MessageDialog.New (
			chrome.MainWindow,
			Translations.GetString ("Clear the list of recent files?"),
			Translations.GetString ("The files themselves are not deleted."));

		dialog.AddResponse (cancelResponse, Translations.GetString ("_Cancel"));
		dialog.AddResponse (clearResponse, Translations.GetString ("C_lear"));
		dialog.SetResponseAppearance (clearResponse, Adw.ResponseAppearance.Destructive);
		dialog.CloseResponse = cancelResponse;
		dialog.DefaultResponse = cancelResponse;

		if (await dialog.RunAsync () == clearResponse)
			recent_files.ClearFiles ();
	}

	private void FilesChanged (object? sender, EventArgs e)
	{
		// The first file has just been opened or saved.
		if (recent_files.FileUris.FirstOrDefault () is string uri
			&& workspace.ActiveDocumentOrDefault is Document document
			&& document.File?.GetUri () == uri)
			thumbnails.Update (uri, document);

		thumbnails.KeepOnly (recent_files.FileUris);

		UpdateMenu ();
	}

	private void UpdateMenu ()
	{
		file.OpenRecentMenu.RemoveAll ();
		file.ClearRecentFiles.Sensitive = recent_files.FileUris.Count > 0;

		if (recent_files.FileUris.Count == 0) {
			// This item can't be selected, because it doesn't have an action.
			file.OpenRecentMenu.AppendItem (Gio.MenuItem.New (Translations.GetString ("(none)"), "app.none"));
			return;
		}

		IReadOnlyList<Gio.File> files = [.. recent_files.FileUris.Select (Gio.FileHelper.NewForUri)];
		HashSet<string> repeatedNames = [.. files.GroupBy (GetName).Where (group => group.Count () > 1).Select (group => group.Key)];

		Gio.Menu fileSection = Gio.Menu.New ();

		foreach (Gio.File recentFile in files) {

			string name = GetName (recentFile);

			// Show the folder if there are several files with the same name.
			string label =
				repeatedNames.Contains (name) && recentFile.GetParent () is Gio.File parent
				? $"{name} ({parent.GetParseName ()})"
				: name;

			// An underscore would be interpreted as a keyboard shortcut.
			Gio.MenuItem item = Gio.MenuItem.New (label.Replace ("_", "__"), null);
			item.SetActionAndTargetValue ($"app.{file.OpenRecent.Name}", GLib.Variant.NewString (recentFile.GetUri ()));

			if (thumbnails.Load (recentFile.GetUri ()) is Gio.Icon thumbnail)
				item.SetIcon (thumbnail);

			fileSection.AppendItem (item);
		}

		Gio.Menu clearSection = Gio.Menu.New ();
		clearSection.AppendItem (file.ClearRecentFiles.CreateMenuItem ());

		file.OpenRecentMenu.AppendSection (null, fileSection);
		file.OpenRecentMenu.AppendSection (null, clearSection);
	}

	private static string GetName (Gio.File file)
		=> file.GetBasename () ?? file.GetParseName ();
}
