using System;
using System.Globalization;
using Pinta.Core;

namespace Pinta;

/// <summary>
/// Applies the preferences that affect the appearance of the entire application.
/// </summary>
internal sealed class AppearanceController
{
	private readonly PreferencesManager preferences;
	private readonly Gtk.CssProvider canvas_style;
	private readonly bool system_animations;

	private string current_css = string.Empty;

	internal AppearanceController (PreferencesManager preferences)
	{
		this.preferences = preferences;

		// Don't enable animations if they are disabled for the entire system.
		system_animations = Gtk.Settings.GetDefault ()!.GtkEnableAnimations;

		// This needs a higher priority than style.css
		canvas_style = Gtk.CssProvider.New ();
		Gtk.StyleContext.AddProviderForDisplay (
			Gdk.Display.GetDefault ()!,
			canvas_style,
			Gtk.Constants.STYLE_PROVIDER_PRIORITY_APPLICATION + 1);

		preferences.Changed += (_, _) => Apply ();

		Apply ();
	}

	private void Apply ()
	{
		Adw.StyleManager.GetDefault ().SetColorScheme (preferences.ColorScheme switch {
			UserInterfaceColorScheme.Light => Adw.ColorScheme.ForceLight,
			_ => Adw.ColorScheme.ForceDark,
		});

		Gtk.Settings.GetDefault ()!.GtkEnableAnimations = system_animations && preferences.EnableAnimations;

		string css = CreateCanvasStyle ();
		if (css == current_css)
			return;

		canvas_style.LoadFromString (css);
		current_css = css;
	}

	private string CreateCanvasStyle ()
	{
		string css = string.Empty;

		if (!preferences.CanvasShadow)
			css += "#canvas { box-shadow: none; }\n";

		if (preferences.UseCustomCanvasBorderColor)
			css += string.Create (
				CultureInfo.InvariantCulture,
				$".canvas-area {{ background-color: #{preferences.CanvasBorderColor.ToHex (addAlpha: false)}; }}\n");

		return css;
	}
}
