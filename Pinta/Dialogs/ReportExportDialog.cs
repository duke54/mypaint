using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using Pinta.Core;

namespace Pinta;

/// <summary>
/// Saves or sends the open feature requests and bug reports as a prompt for Claude.
/// </summary>
internal sealed class ReportExportDialog
{
	private const string DEFAULT_REPOSITORY = "duke54/peters-paint-reports";
	private const string KEY_FILE = "access-key";

	private static readonly HttpClient http_client = new () { Timeout = TimeSpan.FromMinutes (1) };

	private readonly ReportStore store;
	private readonly SettingsManager settings;
	private readonly SystemManager system;

	private readonly Adw.Window window;
	private readonly Adw.SwitchRow bugs_row;
	private readonly Adw.SwitchRow features_row;
	private readonly Gtk.Label status;
	private readonly Adw.EntryRow repository_row;
	private readonly Adw.PasswordEntryRow key_row;
	private readonly Adw.ExpanderRow setup_row;
	private readonly Gtk.Button send_button;
	private readonly List<Gtk.Button> save_buttons = [];

	private bool is_sending;

	/// <summary>
	/// The reports were sent, so that their state has changed.
	/// </summary>
	internal event EventHandler? Sent;

	internal ReportExportDialog (
		Gtk.Window parent,
		ReportKind kind,
		ReportStore store,
		SettingsManager settings,
		SystemManager system)
	{
		this.store = store;
		this.settings = settings;
		this.system = system;

		// --- Contents

		bugs_row = CreateKindRow (Translations.GetString ("Bug reports"), ReportKind.Bug);
		features_row = CreateKindRow (Translations.GetString ("Feature requests"), ReportKind.Feature);

		// The other list is included too if it isn't empty, since both are usually sent together.
		bugs_row.Active = bugs_row.Sensitive;
		features_row.Active = features_row.Sensitive;

		Adw.PreferencesGroup contents = Adw.PreferencesGroup.New ();
		contents.Title = Translations.GetString ("Contents");
		contents.Description = Translations.GetString ("The entries are written as a prompt, which asks Claude to fix the bugs and to add the features.");
		contents.Add (kind == ReportKind.Bug ? bugs_row : features_row);
		contents.Add (kind == ReportKind.Bug ? features_row : bugs_row);

		// --- Files

		Adw.PreferencesGroup files = Adw.PreferencesGroup.New ();
		files.Title = Translations.GetString ("Save on this computer");

		files.Add (CreateSaveRow (
			Translations.GetString ("One file"),
			Translations.GetString ("A web page with all texts and images, for an email or a chat"),
			Translations.GetString ("Save File..."),
			SaveFile));
		files.Add (CreateSaveRow (
			Translations.GetString ("Folder"),
			Translations.GetString ("The prompt as a Markdown file, and the images"),
			Translations.GetString ("Save Folder..."),
			SaveFolder));
		files.Add (CreateSaveRow (
			Translations.GetString ("Clipboard"),
			Translations.GetString ("Only the text, without the images"),
			Translations.GetString ("Copy Prompt"),
			CopyPrompt));

		// --- Sending

		repository_row = Adw.EntryRow.New ();
		repository_row.Title = Translations.GetString ("Repository (owner/name)");
		repository_row.SetText (settings.GetSetting (SettingNames.REPORT_REPOSITORY, DEFAULT_REPOSITORY));
		repository_row.OnChanged += (_, _) => Update ();

		key_row = Adw.PasswordEntryRow.New ();
		key_row.Title = Translations.GetString ("Access key");
		key_row.SetText (LoadKey ());
		key_row.OnChanged += (_, _) => Update ();

		Adw.ActionRow createRow = Adw.ActionRow.New ();
		createRow.Title = Translations.GetString ("Create an access key");
		createRow.Subtitle = Translations.GetString ("In the prepared form on GitHub, choose \"Only select repositories\" and the repository, then \"Generate token\". The key can only change this repository.");
		createRow.AddSuffix (CreateRowButton (Translations.GetString ("Open Form"), OpenKeyForm));

		setup_row = Adw.ExpanderRow.New ();
		setup_row.Title = Translations.GetString ("Setup");
		setup_row.Subtitle = Translations.GetString ("Needed once");
		setup_row.AddRow (repository_row);
		setup_row.AddRow (createRow);
		setup_row.AddRow (key_row);
		setup_row.Expanded = key_row.GetText ().Length == 0;

		send_button = CreateRowButton (Translations.GetString ("Send"), Send);
		send_button.AddCssClass ("suggested-action");

		Adw.ActionRow sendRow = Adw.ActionRow.New ();
		sendRow.Title = Translations.GetString ("Private repository on GitHub");
		sendRow.Subtitle = Translations.GetString ("Claude can read the list there. Only this list and its images are sent.");
		sendRow.AddSuffix (send_button);

		Adw.PreferencesGroup online = Adw.PreferencesGroup.New ();
		online.Title = Translations.GetString ("Send online");
		online.Add (sendRow);
		online.Add (setup_row);

		// --- Window

		status = Gtk.Label.New (string.Empty);
		status.Wrap = true;
		status.SetAllMargins (10);

		Adw.PreferencesPage page = Adw.PreferencesPage.New ();
		page.Add (contents);
		page.Add (files);
		page.Add (online);

		Adw.ToolbarView layout = Adw.ToolbarView.New ();
		layout.AddTopBar (Adw.HeaderBar.New ());
		layout.SetContent (page);
		layout.AddBottomBar (status);

		window = Adw.Window.New ();
		window.Title = Translations.GetString ("Export or Send");
		window.TransientFor = parent;
		window.Modal = true;
		window.DefaultWidth = 640;
		window.DefaultHeight = 690;
		window.SetContent (layout);

		Gtk.EventControllerKey keys = Gtk.EventControllerKey.New ();
		keys.OnKeyPressed += (_, args) => {
			if (args.GetKey ().Value != Gdk.Constants.KEY_Escape)
				return false;
			window.Close ();
			return true;
		};
		window.AddController (keys);

		Update ();
	}

	internal void Present () => window.Present ();

	private Adw.SwitchRow CreateKindRow (string title, ReportKind kind)
	{
		int count = store.GetOpenReports (kind).Count ();
		Adw.SwitchRow row = Adw.SwitchRow.New ();
		row.Title = title;
		row.Subtitle = count == 1 ? Translations.GetString ("1 open entry") : Translations.GetString ("{0} open entries", count);
		row.Sensitive = count > 0;
		Adw.SwitchRow.ActivePropertyDefinition.Notify (row, (_, _) => Update ());
		return row;
	}

	private Adw.ActionRow CreateSaveRow (string title, string subtitle, string button, Action action)
	{
		Adw.ActionRow row = Adw.ActionRow.New ();
		row.Title = title;
		row.Subtitle = subtitle;
		Gtk.Button widget = CreateRowButton (button, action);
		save_buttons.Add (widget);
		row.AddSuffix (widget);
		return row;
	}

	private static Gtk.Button CreateRowButton (string label, Action action)
	{
		Gtk.Button button = Gtk.Button.NewWithLabel (label);
		button.Valign = Gtk.Align.Center;
		button.OnClicked += (_, _) => action ();
		return button;
	}

	private void Update ()
	{
		// The first call is before all widgets exist.
		if (send_button is null)
			return;

		bool hasReports = bugs_row.Active || features_row.Active;

		foreach (Gtk.Button button in save_buttons)
			button.Sensitive = hasReports;

		send_button.Sensitive =
			hasReports
			&& !is_sending
			&& key_row.GetText ().Length > 0
			&& ReportUploader.IsRepositoryName (repository_row.GetText ().Trim ());

		if (!hasReports)
			status.SetText (Translations.GetString ("There are no open entries yet. A new entry is included after \"Add to List\"."));
	}

	private List<Report> GetReports ()
		=> [
			.. bugs_row.Active ? store.GetOpenReports (ReportKind.Bug) : [],
			.. features_row.Active ? store.GetOpenReports (ReportKind.Feature) : [],
		];

	#region Saving

	private async void SaveFile ()
	{
		using Gtk.FileDialog dialog = Gtk.FileDialog.New ();
		dialog.Title = Translations.GetString ("Save the List");
		dialog.InitialName = $"peters-paint-reports-{DateTime.Now:yyyy-MM-dd}.html";
		dialog.Modal = true;

		Gio.File? file;

		try {
			file = await dialog.SaveAsync (window);
		} catch (GLib.GException) {
			return; // The dialog was closed.
		}

		if (file?.GetPath () is not string path)
			return;

		Run (() => {
			File.WriteAllText (path, ReportExport.CreateHtml (store, GetReports ()), Encoding.UTF8);
			return Translations.GetString ("Saved: {0}", path);
		});
	}

	private async void SaveFolder ()
	{
		using Gtk.FileDialog dialog = Gtk.FileDialog.New ();
		dialog.Title = Translations.GetString ("Choose the Place for the New Folder");
		dialog.Modal = true;

		Gio.File? parent;

		try {
			parent = await dialog.SelectFolderAsync (window);
		} catch (GLib.GException) {
			return; // The dialog was closed.
		}

		if (parent?.GetPath () is not string parentPath)
			return;

		Run (() => {
			string directory = Path.Combine (parentPath, $"peters-paint-reports-{DateTime.Now:yyyy-MM-dd-HHmmss}");

			foreach (ReportFile file in ReportExport.CreateFiles (store, GetReports ())) {
				string path = Path.Combine (directory, file.Path);
				Directory.CreateDirectory (Path.GetDirectoryName (path)!);
				File.WriteAllBytes (path, file.Content);
			}

			return Translations.GetString ("Saved: {0}", directory);
		});
	}

	private void CopyPrompt ()
	{
		GdkExtensions.GetDefaultClipboard ().SetText (ReportExport.CreatePrompt (GetReports (), (_, image) => $"[{image}, not included in this text]"));
		status.SetText (Translations.GetString ("The prompt was copied to the clipboard."));
	}

	private void Run (Func<string> action)
	{
		try {
			status.SetText (action ());
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			status.SetText (Translations.GetString ("The list could not be saved: {0}", e.Message));
		}
	}

	#endregion

	#region Sending

	private string GetKeyPath ()
		=> Path.Combine (settings.GetUserSettingsDirectory (), KEY_FILE);

	private string LoadKey ()
		=> File.Exists (GetKeyPath ()) ? File.ReadAllText (GetKeyPath ()).Trim () : string.Empty;

	/// <summary>
	/// Stores the access key in a file that can't be read by other users of the computer.
	/// </summary>
	private void SaveKey (string key)
	{
		if (key == LoadKey ())
			return;

		FileStreamOptions options = new () { Mode = FileMode.Create, Access = FileAccess.Write };

		if (!OperatingSystem.IsWindows ())
			options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

		File.Delete (GetKeyPath ());
		using FileStream file = new (GetKeyPath (), options);
		file.Write (Encoding.UTF8.GetBytes (key));
	}

	private async void OpenKeyForm ()
	{
		string repository = repository_row.GetText ().Trim ();
		string owner = ReportUploader.IsRepositoryName (repository) ? repository.Split ('/')[0] : string.Empty;

		// See https://docs.github.com/en/authentication/keeping-your-account-and-data-secure/managing-your-personal-access-tokens
		await system.LaunchUri (
			"https://github.com/settings/personal-access-tokens/new"
			+ "?name=Peters+Paint+reports"
			+ "&description=" + Uri.EscapeDataString ($"Please choose \"Only select repositories\" and {repository}")
			+ "&target_name=" + Uri.EscapeDataString (owner)
			+ "&expires_in=366&contents=write");
	}

	private async void Send ()
	{
		List<Report> reports = GetReports ();
		string repository = repository_row.GetText ().Trim ();
		string key = key_row.GetText ().Trim ();

		is_sending = true;
		Update ();
		status.SetText (Translations.GetString ("The list is being sent..."));

		try {
			ReportUploader uploader = new (http_client, repository, key);
			List<ReportFile> files = [.. ReportExport.CreateFiles (store, reports)];
			int count = await uploader.SendAsync (files, "Update the feature requests and bug reports");

			settings.PutSetting (SettingNames.REPORT_REPOSITORY, repository);
			SaveKey (key);

			DateTime time = DateTime.UtcNow;
			foreach (Report report in reports)
				report.Sent = time;
			store.Save ();

			setup_row.Expanded = false;
			status.SetText (count == 0
				? Translations.GetString ("The repository already contains the current list.")
				: Translations.GetString ("The list was sent. Claude can now be asked to read the repository {0}.", repository));

			Sent?.Invoke (this, EventArgs.Empty);
		} catch (Exception e) when (e is ReportUploadException or IOException or UnauthorizedAccessException) {
			status.SetText (e.Message);
		}

		is_sending = false;
		Update ();
	}

	#endregion
}
