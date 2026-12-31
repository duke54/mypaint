using System;

namespace Pinta.Core;

/// <summary>
/// The commands for the development of the application: requests for new features and bug reports.
/// </summary>
public sealed class DevActions
{
	public Command NewFeatureRequest { get; }
	public Command ReportBug { get; }

	/// <summary>
	/// An error occurred, and the user wants to report it. The argument is the error message.
	/// </summary>
	public event Action<string>? ErrorReportRequested;

	public DevActions ()
	{
		NewFeatureRequest = new Command (
			"newfeaturerequest",
			Translations.GetString ("New Feature Request..."),
			null,
			Resources.Icons.DevFeatureRequest);

		ReportBug = new Command (
			"reportbug",
			Translations.GetString ("Report Bug..."),
			null,
			Resources.Icons.DevReportBug);
	}

	public void RegisterActions (Gtk.Application app, Gio.Menu menu)
	{
		menu.AppendItem (NewFeatureRequest.CreateMenuItem ());
		menu.AppendItem (ReportBug.CreateMenuItem ());

		app.AddCommands ([
			NewFeatureRequest,
			ReportBug]);
	}

	public void RequestErrorReport (string error)
		=> ErrorReportRequested?.Invoke (error);
}
