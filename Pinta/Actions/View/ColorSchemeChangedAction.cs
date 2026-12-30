using System;
using Gio;
using Pinta.Core;

namespace Pinta.Actions;

internal sealed class ColorSchemeChangedAction : IActionHandler
{
	private readonly ViewActions view;
	private readonly PreferencesManager preferences;

	internal ColorSchemeChangedAction (
		ViewActions view,
		PreferencesManager preferences)
	{
		this.view = view;
		this.preferences = preferences;
	}

	void IActionHandler.Initialize ()
	{
		view.ColorScheme.OnActivate += Activated;
		preferences.Changed += PreferencesChanged;
		UpdateMenu ();
	}

	void IActionHandler.Uninitialize ()
	{
		view.ColorScheme.OnActivate -= Activated;
		preferences.Changed -= PreferencesChanged;
	}

	private void Activated (SimpleAction action, SimpleAction.ActivateSignalArgs args)
	{
		preferences.ColorScheme = (UserInterfaceColorScheme) args.Parameter!.GetInt32 ();
	}

	private void PreferencesChanged (object? sender, EventArgs e)
		=> UpdateMenu ();

	/// <summary>
	/// The menu shows the current color scheme, which can also be changed in the Settings window.
	/// </summary>
	private void UpdateMenu ()
	{
		view.ColorScheme.ChangeState (GLib.Variant.NewInt32 ((int) preferences.ColorScheme));
	}
}
