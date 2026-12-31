using System;

namespace Pinta.Core;

/// <summary>
/// The color schemes that can be chosen for the user interface.
/// The values are stored in the settings file.
/// </summary>
public enum UserInterfaceColorScheme
{
	Light = 1,
	Dark = 2,
}

/// <summary>
/// Options that are chosen in the Settings window and apply to the entire application.
/// </summary>
public sealed class PreferencesManager
{
	public const int DEFAULT_CHECKERBOARD_BRIGHTNESS = 75;
	public static Cairo.Color DefaultCanvasBorderColor { get; } = new (128 / 255.0, 128 / 255.0, 128 / 255.0);

	private readonly SettingsManager settings;

	/// <summary>
	/// Raised after any of the preferences has changed.
	/// </summary>
	public event EventHandler? Changed;

	public PreferencesManager (SettingsManager settings)
	{
		this.settings = settings;
	}

	/// <summary>
	/// Whether the user interface and the selection outline are animated.
	/// </summary>
	public bool EnableAnimations {
		get => settings.GetSetting (SettingNames.ENABLE_ANIMATIONS, true);
		set => Update (SettingNames.ENABLE_ANIMATIONS, EnableAnimations, value);
	}

	/// <summary>
	/// Whether a floating window that covers the image is partially transparent as long as it isn't used.
	/// </summary>
	public bool TranslucentWindows {
		get => settings.GetSetting (SettingNames.TRANSLUCENT_WINDOWS, true);
		set => Update (SettingNames.TRANSLUCENT_WINDOWS, TranslucentWindows, value);
	}

	/// <summary>
	/// Whether an image that is larger than the window can be scrolled past its edges.
	/// </summary>
	public bool Overscroll {
		get => settings.GetSetting (SettingNames.OVERSCROLL, true);
		set => Update (SettingNames.OVERSCROLL, Overscroll, value);
	}

	/// <summary>
	/// Whether the canvas scrolls when a drawing tool is dragged to the edge of the window.
	/// </summary>
	public bool AutoScroll {
		get => settings.GetSetting (SettingNames.AUTO_SCROLL, true);
		set => Update (SettingNames.AUTO_SCROLL, AutoScroll, value);
	}

	/// <summary>
	/// Whether the nearest visible layer is selected after hiding the current layer.
	/// </summary>
	public bool AutoSelectVisibleLayer {
		get => settings.GetSetting (SettingNames.AUTO_SELECT_VISIBLE_LAYER, false);
		set => Update (SettingNames.AUTO_SELECT_VISIBLE_LAYER, AutoSelectVisibleLayer, value);
	}

	public UserInterfaceColorScheme ColorScheme {
		get {
			int value = settings.GetSetting (SettingNames.COLOR_SCHEME, (int) UserInterfaceColorScheme.Dark);
			return value == (int) UserInterfaceColorScheme.Light
				? UserInterfaceColorScheme.Light
				: UserInterfaceColorScheme.Dark;
		}
		set => Update (SettingNames.COLOR_SCHEME, (int) ColorScheme, (int) value);
	}

	/// <summary>
	/// Code of the language for the user interface (e.g. "pt_BR"), or an empty
	/// string to use the language of the system.
	/// A change takes effect the next time the application starts.
	/// </summary>
	public string Language {
		get => GetLanguage (settings);
		set => Update (SettingNames.LANGUAGE, Language, value);
	}

	/// <summary>
	/// Reads the chosen language directly from the settings. This is required during
	/// startup, because the translations are loaded before any other service is created.
	/// </summary>
	public static string GetLanguage (ISettingsService settings)
		=> settings.GetSetting (SettingNames.LANGUAGE, string.Empty);

	/// <summary>
	/// Whether a shadow is drawn around the canvas.
	/// </summary>
	public bool CanvasShadow {
		get => settings.GetSetting (SettingNames.CANVAS_SHADOW, true);
		set => Update (SettingNames.CANVAS_SHADOW, CanvasShadow, value);
	}

	/// <summary>
	/// Whether <see cref="CanvasBorderColor"/> is used for the area around the canvas,
	/// instead of the color from the color scheme.
	/// </summary>
	public bool UseCustomCanvasBorderColor {
		get => settings.GetSetting (SettingNames.CANVAS_CUSTOM_BORDER, false);
		set => Update (SettingNames.CANVAS_CUSTOM_BORDER, UseCustomCanvasBorderColor, value);
	}

	public Cairo.Color CanvasBorderColor {
		get {
			string hex = settings.GetSetting (SettingNames.CANVAS_BORDER_COLOR, string.Empty);
			return Cairo.Color.FromHex (hex) ?? DefaultCanvasBorderColor;
		}
		set => Update (SettingNames.CANVAS_BORDER_COLOR, CanvasBorderColor.ToHex (), value.ToHex ());
	}

	/// <summary>
	/// Brightness of the darker squares of the transparency checkerboard, in percent.
	/// </summary>
	public int CheckerboardBrightness {
		get => Math.Clamp (settings.GetSetting (SettingNames.CHECKERBOARD_BRIGHTNESS, DEFAULT_CHECKERBOARD_BRIGHTNESS), 0, 100);
		set => Update (SettingNames.CHECKERBOARD_BRIGHTNESS, CheckerboardBrightness, Math.Clamp (value, 0, 100));
	}

	/// <summary>
	/// Whether each new text and shape gets its own layer. Otherwise, they are drawn on the current layer.
	/// </summary>
	public bool SeparateObjectLayers {
		get => settings.GetSetting (SettingNames.SEPARATE_OBJECT_LAYERS, true);
		set => Update (SettingNames.SEPARATE_OBJECT_LAYERS, SeparateObjectLayers, value);
	}

	/// <summary>
	/// Writes the preferences to disk, so that they are kept even if the application does not exit normally.
	/// </summary>
	public void Save ()
		=> settings.TrySaveSettings ();

	private void Update<T> (string key, T currentValue, T newValue) where T : notnull
	{
		if (currentValue.Equals (newValue))
			return;

		settings.PutSetting (key, newValue);
		Changed?.Invoke (this, EventArgs.Empty);
	}
}
