using System;
using System.IO;
using Pinta.Core;

namespace Pinta.Actions;

/// <summary>
/// Opens the windows for new feature requests and bug reports.
/// </summary>
internal sealed class ReportsAction : IActionHandler
{
	private const string DIRECTORY = "reports";

	private readonly DevActions dev;
	private readonly ChromeManager chrome;
	private readonly EffectsManager effects;
	private readonly SettingsManager settings;
	private readonly SystemManager system;
	private readonly ToolManager tools;
	private readonly WorkspaceManager workspace;

	private ReportStore? store;
	private ReportsWindow? features_window;
	private ReportsWindow? bugs_window;

	internal ReportsAction (
		DevActions dev,
		ChromeManager chrome,
		EffectsManager effects,
		SettingsManager settings,
		SystemManager system,
		ToolManager tools,
		WorkspaceManager workspace)
	{
		this.dev = dev;
		this.chrome = chrome;
		this.effects = effects;
		this.settings = settings;
		this.system = system;
		this.tools = tools;
		this.workspace = workspace;
	}

	void IActionHandler.Initialize ()
	{
		dev.NewFeatureRequest.Activated += ShowFeatures;
		dev.ReportBug.Activated += ShowBugs;
		dev.ErrorReportRequested += ShowError;
	}

	void IActionHandler.Uninitialize ()
	{
		dev.NewFeatureRequest.Activated -= ShowFeatures;
		dev.ReportBug.Activated -= ShowBugs;
		dev.ErrorReportRequested -= ShowError;
	}

	private void ShowFeatures (object sender, EventArgs e)
	{
		if (features_window is null) {
			features_window = CreateWindow (ReportKind.Feature);
			features_window.Closed += (_, _) => features_window = null;
		}

		features_window.Present ();
	}

	private void ShowBugs (object sender, EventArgs e) => ShowBugs ();

	private void ShowError (string error) => ShowBugs ().SetError (error);

	private ReportsWindow ShowBugs ()
	{
		if (bugs_window is null) {
			bugs_window = CreateWindow (ReportKind.Bug);
			bugs_window.Closed += (_, _) => bugs_window = null;
		}

		bugs_window.Present ();
		return bugs_window;
	}

	private ReportsWindow CreateWindow (ReportKind kind)
	{
		// Both windows use the same list.
		store ??= new ReportStore (Path.Combine (settings.GetUserSettingsDirectory (), DIRECTORY));

		return new ReportsWindow (kind, store, chrome, effects, settings, system, tools, workspace);
	}
}
