using System;
using Pinta.Core;

namespace Pinta.Actions;

internal sealed class SettingsAction : IActionHandler
{
	private readonly AppActions app;
	private readonly ChromeManager chrome;
	private readonly PreferencesManager preferences;
	private readonly SettingsManager settings;
	private readonly ToolManager tools;
	private readonly PaintBrushManager paint_brushes;

	private SettingsDialog? dialog;

	internal SettingsAction (
		AppActions app,
		ChromeManager chrome,
		PreferencesManager preferences,
		SettingsManager settings,
		ToolManager tools,
		PaintBrushManager paintBrushes)
	{
		this.app = app;
		this.chrome = chrome;
		this.preferences = preferences;
		this.settings = settings;
		this.tools = tools;
		paint_brushes = paintBrushes;
	}

	void IActionHandler.Initialize ()
	{
		app.Settings.Activated += Activated;
	}

	void IActionHandler.Uninitialize ()
	{
		app.Settings.Activated -= Activated;
	}

	private void Activated (object sender, EventArgs e)
	{
		if (dialog is not null) {
			dialog.Present ();
			return;
		}

		dialog = new SettingsDialog (chrome, preferences, settings, tools, paint_brushes);
		dialog.Closed += (_, _) => {
			// All changes apply immediately, so they only need to be stored.
			settings.TrySaveSettings ();
			dialog = null;
		};
		dialog.Present ();
	}
}
