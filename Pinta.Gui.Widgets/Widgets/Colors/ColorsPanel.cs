using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;
using Pinta.Resources;

namespace Pinta.Gui.Widgets;

/// <summary>
/// The content of the Colors window, for the primary and the secondary color and the palette. Changes are applied immediately.
/// </summary>
public sealed class ColorsPanel : Gtk.Box
{
	private const string SETTING_SHOW_ALL = "colors-panel-show-all";

	private const int WHEEL_SIZE = 152;
	private const int SPACING = 4;
	private const int COLUMN_SPACING = 24;

	private static readonly ImmutableArray<int> hue_steps = [0, 60, 120, 180, 240, 300, 360];

	private readonly IPaletteService palette;
	private readonly IChromeService chrome;

	private readonly ColorTargetSelector target;
	private readonly ColorWheel wheel;
	private readonly Gtk.ToggleButton add_button;
	private readonly Gtk.Entry hex_entry;
	private readonly Gtk.EventControllerFocus hex_focus;

	private readonly ColorSlider hue_slider;
	private readonly ColorSlider saturation_slider;
	private readonly ColorSlider value_slider;
	private readonly ColorSlider red_slider;
	private readonly ColorSlider green_slider;
	private readonly ColorSlider blue_slider;
	private readonly ColorSlider opacity_slider;

	private EditableColor current_color = new (new Color (0, 0, 0));
	private bool is_updating;
	private bool is_updating_hex;
	private bool is_dialog_open;

	/// <summary>
	/// Raised after the user has shown or hidden the sliders, which changes the size.
	/// </summary>
	public event EventHandler? SizeChanged;

	/// <param name="paletteMenu">Commands for the entire palette</param>
	/// <param name="showSliders">Whether the sliders are shown until the user has used the button for the first time</param>
	public ColorsPanel (
		IPaletteService palette,
		IChromeService chrome,
		ISettingsService settings,
		Gio.MenuModel paletteMenu,
		bool showSliders)
	{
		this.palette = palette;
		this.chrome = chrome;

		target = new ColorTargetSelector (palette);
		target.TargetChanged += (_, _) => LoadColor ();
		target.SwapClicked += (_, _) => SwapColors ();
		target.ResetClicked += (_, _) => ResetColors ();
		target.DialogRequested += (_, _) => EditColorsInDialog ();

		wheel = new ColorWheel (WHEEL_SIZE);
		wheel.ColorChanged += (_, _) => EditHsv (hue: wheel.Hue, saturation: wheel.Saturation);
		wheel.EditingFinished += (_, _) => FinishEditing ();

		add_button = new Gtk.ToggleButton {
			IconName = Icons.PaletteAddColor,
			TooltipText = Translations.GetString ("Add the color to the palette: click the color that should be replaced"),
			CanFocus = false,
		};
		add_button.AddCssClass (Styles.PaletteButton);

		Gtk.MenuButton paletteButton = new () {
			Child = Gtk.Image.NewFromIconName (Icons.Palette),
			AlwaysShowArrow = true,
			MenuModel = paletteMenu,
			TooltipText = Translations.GetString ("Palette"),
			CanFocus = false,
		};
		paletteButton.AddCssClass (Styles.PaletteButton);

		Gtk.Box paletteButtons = GtkExtensions.BoxHorizontal ([add_button, paletteButton]);
		paletteButtons.Vexpand = true;
		paletteButtons.Valign = Gtk.Align.End;

		Gtk.Box targetBox = GtkExtensions.BoxVertical ([target, paletteButtons]);

		Gtk.Button moreButton = Gtk.Button.New ();
		moreButton.TooltipText = Translations.GetString ("Show the sliders for red, green, blue, hue, saturation, value, and opacity");
		moreButton.Halign = Gtk.Align.End;
		moreButton.CanFocus = false;

		Gtk.Box wheelBox = GtkExtensions.BoxVertical ([moreButton, wheel]);
		wheelBox.Spacing = SPACING;

		// The palette is as wide as the wheel and the colors on its left side.
		Gtk.Box selectionBox = GtkExtensions.BoxHorizontal ([targetBox, wheelBox]);

		PaletteView paletteView = new (palette);
		paletteView.ColorClicked += (_, args) => HandlePaletteClick (args.Index, args.Button);

		Gtk.Box leftBox = GtkExtensions.BoxVertical ([selectionBox, paletteView]);
		leftBox.Spacing = SPACING;

		hex_entry = new Gtk.Entry {
			WidthChars = 8,
			MaxWidthChars = 8,
			MaxLength = 9,
			Hexpand = true,
			Halign = Gtk.Align.End,
			TooltipText = Translations.GetString ("Hexadecimal color (red, green, blue, opacity)"),
		};
		hex_entry.SetAlignment (1);
		hex_entry.AddCssClass (Styles.NumberField);
		hex_entry.OnChanged += (_, _) => ReadHexColor ();
		hex_entry.OnActivate += (_, _) => ColorPanelFocus.ReturnToCanvas ();

		hex_focus = Gtk.EventControllerFocus.New ();
		hex_focus.OnLeave += (_, _) => {
			UpdateView ();
			FinishEditing ();
		};
		hex_entry.AddController (hex_focus);

		Gtk.Box hexBox = GtkExtensions.BoxHorizontal ([Gtk.Label.New (Translations.GetString ("Hex:")), hex_entry]);

		// Translators: these are the first letters of the names of the sliders for the parts of a color.
		red_slider = CreateSlider (Translations.GetString ("R:"), Translations.GetString ("Red"), 255, slider => EditColor (current_color.Color with { R = slider.Value }));
		green_slider = CreateSlider (Translations.GetString ("G:"), Translations.GetString ("Green"), 255, slider => EditColor (current_color.Color with { G = slider.Value }));
		blue_slider = CreateSlider (Translations.GetString ("B:"), Translations.GetString ("Blue"), 255, slider => EditColor (current_color.Color with { B = slider.Value }));
		hue_slider = CreateSlider (Translations.GetString ("H:"), Translations.GetString ("Hue"), 360, slider => EditHsv (hue: slider.Value * 360));
		saturation_slider = CreateSlider (Translations.GetString ("S:"), Translations.GetString ("Saturation"), 100, slider => EditHsv (saturation: slider.Value));
		value_slider = CreateSlider (Translations.GetString ("V:"), Translations.GetString ("Value (brightness)"), 100, slider => EditHsv (value: slider.Value));
		opacity_slider = CreateSlider (string.Empty, Translations.GetString ("Opacity"), 255, slider => EditColor (current_color.Color with { A = slider.Value }));

		Gtk.Box sliderBox = GtkExtensions.BoxVertical ([
			CreateHeader (Translations.GetString ("RGB")),
			red_slider,
			green_slider,
			blue_slider,
			hexBox,
			CreateHeader (Translations.GetString ("HSV")),
			hue_slider,
			saturation_slider,
			value_slider,
			CreateHeader (Translations.GetString ("Opacity - Alpha")),
			opacity_slider]);
		sliderBox.Spacing = 4;

		void ShowSliders (bool visible)
		{
			sliderBox.Visible = visible;
			paletteView.ShowsAllColors = visible;
			moreButton.Label = visible
				? $"<< {Translations.GetString ("Less")}"
				: $"{Translations.GetString ("More")} >>";
		}

		ShowSliders (settings.GetSetting (SETTING_SHOW_ALL, showSliders));

		moreButton.OnClicked += (_, _) => {
			ShowSliders (!sliderBox.Visible);
			settings.PutSetting (SETTING_SHOW_ALL, sliderBox.Visible);
			SizeChanged?.Invoke (this, EventArgs.Empty);
		};

		// The number of rows of the palette can change.
		palette.CurrentPalette.PaletteChanged += (_, _) => SizeChanged?.Invoke (this, EventArgs.Empty);

		SetOrientation (Gtk.Orientation.Horizontal);
		Spacing = COLUMN_SPACING;
		AddCssClass (Styles.ColorsPanel);
		Append (leftBox);
		Append (sliderBox);

		palette.PrimaryColorChanged += (_, _) => HandlePaletteChanged (isPrimary: true);
		palette.SecondaryColorChanged += (_, _) => HandlePaletteChanged (isPrimary: false);

		LoadColor ();
	}

	/// <summary>
	/// Edits the other one of the primary and the secondary color.
	/// </summary>
	public void SwitchTarget ()
		=> target.IsPrimary = !target.IsPrimary;

	/// <summary>
	/// Creates a title with a line to the edge of the window.
	/// </summary>
	private static Gtk.Box CreateHeader (string title)
	{
		Gtk.Separator line = Gtk.Separator.New (Gtk.Orientation.Horizontal);
		line.Hexpand = true;
		line.Valign = Gtk.Align.Center;

		Gtk.Box result = GtkExtensions.BoxHorizontal ([Gtk.Label.New (title), line]);
		result.Spacing = 6;
		return result;
	}

	private ColorSlider CreateSlider (string label, string tooltip, int maximum, Action<ColorSlider> edit)
	{
		ColorSlider result = new (label, tooltip, maximum);
		result.ValueChanged += (_, _) => edit (result);
		result.EditingFinished += (_, _) => FinishEditing ();
		return result;
	}

	private Color TargetColor
		=> target.IsPrimary ? palette.PrimaryColor : palette.SecondaryColor;

	private void HandlePaletteChanged (bool isPrimary)
	{
		target.QueueDraw ();

		if (isPrimary == target.IsPrimary && !is_updating && TargetColor != current_color.Color)
			LoadColor ();
	}

	private void LoadColor ()
	{
		current_color = new EditableColor (TargetColor);
		UpdateView ();
	}

	private void EditHsv (double? hue = null, double? saturation = null, double? value = null)
		=> SetCurrentColor (current_color.WithHsv (hue, saturation, value));

	private void EditColor (Color color)
		=> SetCurrentColor (current_color.WithColor (EditableColor.RoundToBytes (color)));

	private void SetCurrentColor (EditableColor color)
	{
		current_color = color;

		is_updating = true;

		try {
			// The recently used colors would be replaced by all colors in between.
			palette.SetColor (target.IsPrimary, color.Color, addToRecent: false);
		} finally {
			is_updating = false;
		}

		UpdateView ();
	}

	/// <summary>
	/// Adds the final color to the recently used colors.
	/// </summary>
	private void FinishEditing ()
	{
		if (!palette.RecentlyUsedColors.Contains (current_color.Color))
			palette.SetColor (target.IsPrimary, current_color.Color, addToRecent: true);
	}

	private void ReadHexColor ()
	{
		if (is_updating_hex || !hex_focus.ContainsFocus || Color.FromHex (hex_entry.GetText ().Trim ()) is not Color color)
			return;

		// The text must not change while the user is typing.
		is_updating_hex = true;

		try {
			SetCurrentColor (current_color.WithColor (color));
		} finally {
			is_updating_hex = false;
		}
	}

	private void SwapColors ()
	{
		Color primary = palette.PrimaryColor;
		palette.SetColor (true, palette.SecondaryColor, addToRecent: false);
		palette.SetColor (false, primary, addToRecent: false);
	}

	private void ResetColors ()
	{
		palette.PrimaryColor = new Color (0, 0, 0);
		palette.SecondaryColor = new Color (1, 1, 1);
	}

	private async void HandlePaletteClick (int index, uint button)
	{
		Color color = palette.CurrentPalette.Colors[index];

		if (add_button.Active) {
			add_button.Active = false;
			palette.CurrentPalette.SetColor (index, current_color.Color);
			return;
		}

		switch (button) {
			case GtkExtensions.MOUSE_LEFT_BUTTON:
				palette.SetColor (target.IsPrimary, color);
				break;
			case GtkExtensions.MOUSE_RIGHT_BUTTON:
				palette.SetColor (!target.IsPrimary, color);
				break;
			default:
				ColorPick? choice = await RunColorPicker (
					new SingleColor (color),
					isLivePalette: false,
					Translations.GetString ("Choose Palette Color"));

				if (choice is SingleColor { Color: Color newColor })
					palette.CurrentPalette.SetColor (index, newColor);

				break;
		}
	}

	private async void EditColorsInDialog ()
	{
		ColorPick? choice = await RunColorPicker (
			new PaletteColors (palette.PrimaryColor, palette.SecondaryColor),
			isLivePalette: true,
			Translations.GetString ("Color Picker"));

		if (choice is not PaletteColors colors)
			return;

		if (palette.PrimaryColor != colors.Primary)
			palette.PrimaryColor = colors.Primary;

		if (palette.SecondaryColor != colors.Secondary)
			palette.SecondaryColor = colors.Secondary;
	}

	/// <returns>null if the dialog was canceled</returns>
	private async Task<ColorPick?> RunColorPicker (ColorPick colors, bool isLivePalette, string title)
	{
		if (is_dialog_open)
			return null;

		is_dialog_open = true;

		using ColorPickerDialog dialog = new (
			chrome.MainWindow,
			palette,
			colors,
			primarySelected: target.IsPrimary,
			isLivePalette,
			title);

		try {
			return await dialog.RunAsync () == Gtk.ResponseType.Ok ? dialog.Colors : null;
		} finally {
			dialog.Destroy ();
			is_dialog_open = false;
		}
	}

	private void UpdateView ()
	{
		Color color = current_color.Color;
		Color opaque = color with { A = 1 };
		HsvColor hsv = current_color.Hsv;

		target.QueueDraw ();
		wheel.SetColor (hsv.Hue, hsv.Sat);

		red_slider.SetValue (color.R, [opaque with { R = 0 }, opaque with { R = 1 }]);
		green_slider.SetValue (color.G, [opaque with { G = 0 }, opaque with { G = 1 }]);
		blue_slider.SetValue (color.B, [opaque with { B = 0 }, opaque with { B = 1 }]);

		hue_slider.SetValue (hsv.Hue / 360, [.. hue_steps.Select (hue => new HsvColor (hue, 1, 1).ToColor ())]);
		saturation_slider.SetValue (hsv.Sat, [new HsvColor (hsv.Hue, 0, hsv.Val).ToColor (), new HsvColor (hsv.Hue, 1, hsv.Val).ToColor ()]);
		value_slider.SetValue (hsv.Val, [new Color (0, 0, 0), new HsvColor (hsv.Hue, hsv.Sat, 1).ToColor ()]);

		opacity_slider.SetValue (color.A, [color with { A = 0 }, opaque]);

		if (is_updating_hex)
			return;

		is_updating_hex = true;
		hex_entry.SetText (color.ToHex (addAlpha: color.A < 1));
		is_updating_hex = false;
	}
}
