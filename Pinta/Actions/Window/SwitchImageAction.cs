using System;
using Pinta.Core;
using Pinta.Docking;

namespace Pinta.Actions;

/// <summary>
/// Activates the next or the previous image, in the order of the tabs.
/// </summary>
internal sealed class SwitchImageAction : IActionHandler
{
	private readonly WindowActions window;
	private readonly ChromeManager chrome;
	private readonly WorkspaceManager workspace;

	internal SwitchImageAction (
		WindowActions window,
		ChromeManager chrome,
		WorkspaceManager workspace)
	{
		this.window = window;
		this.chrome = chrome;
		this.workspace = workspace;
	}

	void IActionHandler.Initialize ()
	{
		window.NextImage.Activated += NextImageActivated;
		window.PreviousImage.Activated += PreviousImageActivated;
		workspace.DocumentActivated += UpdateSensitivity;
		workspace.DocumentClosed += UpdateSensitivity;
		UpdateSensitivity (this, EventArgs.Empty);
	}

	void IActionHandler.Uninitialize ()
	{
		window.NextImage.Activated -= NextImageActivated;
		window.PreviousImage.Activated -= PreviousImageActivated;
		workspace.DocumentActivated -= UpdateSensitivity;
		workspace.DocumentClosed -= UpdateSensitivity;
	}

	private void UpdateSensitivity (object? sender, EventArgs e)
	{
		bool canSwitch = workspace.OpenDocuments.Count > 1;
		window.NextImage.Sensitive = canSwitch;
		window.PreviousImage.Sensitive = canSwitch;
	}

	private void NextImageActivated (object sender, EventArgs e)
		=> ((DockNotebook) chrome.ImageTabsNotebook).ActivateNextTab ();

	private void PreviousImageActivated (object sender, EventArgs e)
		=> ((DockNotebook) chrome.ImageTabsNotebook).ActivatePreviousTab ();
}
