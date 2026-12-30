using System;
using System.Globalization;
using Pinta.Core;
using Pinta.Resources;

namespace Pinta;

/// <summary>
/// Applies the preferences that affect the appearance of the entire application.
/// </summary>
internal sealed class AppearanceController
{
	private readonly PreferencesManager preferences;
	private readonly Gtk.CssProvider color_style;
	private readonly Gtk.CssProvider canvas_style;
	private readonly bool system_animations;

	private string current_colors = string.Empty;
	private string current_css = string.Empty;

	internal AppearanceController (PreferencesManager preferences)
	{
		this.preferences = preferences;

		// Don't enable animations if they are disabled for the entire system.
		system_animations = Gtk.Settings.GetDefault ()!.GtkEnableAnimations;

		color_style = ResourceLoader.LoadCssStyles (GetColorStyle ());

		// This needs a higher priority than style.css
		canvas_style = Gtk.CssProvider.New ();
		Gtk.StyleContext.AddProviderForDisplay (
			Gdk.Display.GetDefault ()!,
			canvas_style,
			Gtk.Constants.STYLE_PROVIDER_PRIORITY_APPLICATION + 1);

		preferences.Changed += (_, _) => Apply ();

		Apply ();
	}

	private string GetColorStyle ()
		=> preferences.ColorScheme == UserInterfaceColorScheme.Light ? "style-light.css" : "style-dark.css";

	private void Apply ()
	{
		string colors = GetColorStyle ();

		if (colors != current_colors) {
			ResourceLoader.ReplaceCssStyles (color_style, colors);
			current_colors = colors;
		}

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
			css += "#canvas { box-shadow: 0px 0px 0px 1px var(--image-border-color); }\n";

		if (preferences.UseCustomCanvasBorderColor)
			css += string.Create (
				CultureInfo.InvariantCulture,
				$".canvas-area, .workspace {{ background-color: #{preferences.CanvasBorderColor.ToHex (addAlpha: false)}; }}\n");

		return css;
	}
}
