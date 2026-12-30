using System;
using Pinta.Core;

namespace Pinta.Actions;

/// <summary>
/// Copies the path of the active image, and shows its file in the file manager.
/// </summary>
internal sealed class FileLocationAction : IActionHandler
{
	private readonly FileActions file;
	private readonly ChromeManager chrome;
	private readonly WorkspaceManager workspace;

	internal FileLocationAction (
		FileActions file,
		ChromeManager chrome,
		WorkspaceManager workspace)
	{
		this.file = file;
		this.chrome = chrome;
		this.workspace = workspace;
	}

	void IActionHandler.Initialize ()
	{
		file.CopyPath.Activated += CopyPathActivated;
		file.OpenContainingFolder.Activated += OpenContainingFolderActivated;
		workspace.ActiveDocumentChanged += UpdateSensitivity;
		workspace.DocumentActivated += DocumentActivated;
		workspace.DocumentClosed += UpdateSensitivity;
		UpdateSensitivity (this, EventArgs.Empty);
	}

	void IActionHandler.Uninitialize ()
	{
		file.CopyPath.Activated -= CopyPathActivated;
		file.OpenContainingFolder.Activated -= OpenContainingFolderActivated;
		workspace.ActiveDocumentChanged -= UpdateSensitivity;
		workspace.DocumentActivated -= DocumentActivated;
		workspace.DocumentClosed -= UpdateSensitivity;
	}

	private Gio.File? ActiveFile => workspace.HasOpenDocuments ? workspace.ActiveDocument.File : null;

	// New images have no file until they are saved, which also changes the name.
	private void DocumentActivated (object? sender, DocumentEventArgs e)
		=> e.Document.Renamed += UpdateSensitivity;

	private void UpdateSensitivity (object? sender, EventArgs e)
	{
		bool hasFile = ActiveFile is not null;
		file.CopyPath.Sensitive = hasFile;
		file.OpenContainingFolder.Sensitive = hasFile;
	}

	private void CopyPathActivated (object sender, EventArgs e)
	{
		// Files that are not on this computer have an address instead of a path.
		if (ActiveFile is Gio.File active)
			GdkExtensions.GetDefaultClipboard ().SetText (active.GetPath () ?? active.GetUri ());
	}

	private async void OpenContainingFolderActivated (object sender, EventArgs e)
	{
		if (ActiveFile is not Gio.File active)
			return;

		try {
			using Gtk.FileLauncher launcher = Gtk.FileLauncher.New (active);
			await launcher.OpenContainingFolderAsync (chrome.MainWindow);
		} catch (GLib.GException ex) {
			await chrome.ShowMessageDialog (
				chrome.MainWindow,
				Translations.GetString ("The folder could not be opened"),
				ex.Message);
		}
	}
}
