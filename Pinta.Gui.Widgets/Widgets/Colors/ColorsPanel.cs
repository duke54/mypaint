using System;
using System.Collections.Immutable;
using System.Linq;
using Cairo;
using Pinta.Core;

namespace Pinta.Gui.Widgets;

/// <summary>
/// A permanent panel for the primary and the secondary color. Changes are applied immediately.
/// </summary>
public sealed class ColorsPanel : Gtk.Box
{
	private const string SETTING_SHOW_ALL = "colors-panel-show-all";

	private const int WHEEL_SIZE = 128;
	private const int SPACING = 4;
	private const int MARGIN = 6;

	private static readonly ImmutableArray<int> hue_steps = [0, 60, 120, 180, 240, 300, 360];

	private readonly IPaletteService palette;

	private readonly ColorTargetSelector target;
	private readonly ColorWheel wheel;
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

	public ColorsPanel (IPaletteService palette, ISettingsService settings)
	{
		this.palette = palette;

		target = new ColorTargetSelector (palette);
		target.TargetChanged += (_, _) => LoadColor ();

		wheel = new ColorWheel (WHEEL_SIZE);
		wheel.ColorChanged += (_, _) => EditHsv (hue: wheel.Hue, saturation: wheel.Saturation);
		wheel.EditingFinished += (_, _) => FinishEditing ();

		Gtk.Button swapButton = Gtk.Button.NewFromIconName (Resources.StandardIcons.EditSwap);
		swapButton.TooltipText = Translations.GetString ("Click to switch between primary and secondary color.");
		swapButton.Valign = Gtk.Align.Center;
		swapButton.AddCssClass (AdwaitaStyles.Flat);
		swapButton.OnClicked += (_, _) => SwapColors ();

		Gtk.Box targetBox = GtkExtensions.BoxHorizontal ([target, swapButton]);
		targetBox.Spacing = SPACING;

		hex_entry = new Gtk.Entry {
			WidthChars = 8,
			MaxWidthChars = 8,
			MaxLength = 9,
			TooltipText = Translations.GetString ("Hexadecimal color (red, green, blue, opacity)"),
		};
		hex_entry.OnChanged += (_, _) => ReadHexColor ();
		hex_entry.OnActivate += (_, _) => ColorPanelFocus.ReturnToCanvas ();

		hex_focus = Gtk.EventControllerFocus.New ();
		hex_focus.OnLeave += (_, _) => {
			UpdateView ();
			FinishEditing ();
		};
		hex_entry.AddController (hex_focus);

		Gtk.Button addButton = Gtk.Button.NewFromIconName (Resources.StandardIcons.ListAdd);
		addButton.TooltipText = Translations.GetString ("Add the color to the palette");
		addButton.AddCssClass (AdwaitaStyles.Flat);
		addButton.OnClicked += (_, _) => AddToPalette ();

		Gtk.ToggleButton moreButton = Gtk.ToggleButton.NewWithLabel (Translations.GetString ("More"));
		moreButton.TooltipText = Translations.GetString ("Show the sliders for red, green, blue, hue, and saturation");
		moreButton.Hexpand = true;

		Gtk.Box buttonBox = GtkExtensions.BoxHorizontal ([addButton, moreButton]);
		buttonBox.Spacing = SPACING;

		Gtk.Box sideBox = GtkExtensions.BoxVertical ([targetBox, hex_entry, buttonBox]);
		sideBox.Spacing = SPACING;
		sideBox.Hexpand = true;
		sideBox.Valign = Gtk.Align.Center;

		Gtk.Box topBox = GtkExtensions.BoxHorizontal ([wheel, sideBox]);
		topBox.Spacing = 2 * SPACING;

		// Translators: these are the first letters of the names of the sliders for the parts of a color.
		value_slider = CreateSlider (Translations.GetString ("V"), Translations.GetString ("Value (brightness)"), 100, slider => EditHsv (value: slider.Value));
		opacity_slider = CreateSlider (Translations.GetString ("O"), Translations.GetString ("Opacity"), 255, slider => EditColor (current_color.Color with { A = slider.Value }));
		red_slider = CreateSlider (Translations.GetString ("R"), Translations.GetString ("Red"), 255, slider => EditColor (current_color.Color with { R = slider.Value }));
		green_slider = CreateSlider (Translations.GetString ("G"), Translations.GetString ("Green"), 255, slider => EditColor (current_color.Color with { G = slider.Value }));
		blue_slider = CreateSlider (Translations.GetString ("B"), Translations.GetString ("Blue"), 255, slider => EditColor (current_color.Color with { B = slider.Value }));
		hue_slider = CreateSlider (Translations.GetString ("H"), Translations.GetString ("Hue"), 360, slider => EditHsv (hue: slider.Value * 360));
		saturation_slider = CreateSlider (Translations.GetString ("S"), Translations.GetString ("Saturation"), 100, slider => EditHsv (saturation: slider.Value));

		Gtk.Box moreBox = GtkExtensions.BoxVertical ([red_slider, green_slider, blue_slider, hue_slider, saturation_slider]);

		moreButton.Active = settings.GetSetting (SETTING_SHOW_ALL, false);
		moreBox.Visible = moreButton.Active;
		moreButton.OnToggled += (_, _) => {
			moreBox.Visible = moreButton.Active;
			settings.PutSetting (SETTING_SHOW_ALL, moreButton.Active);
		};

		// The order is red, green, blue, hue, saturation, value, so the additional sliders are above the others.
		SetOrientation (Gtk.Orientation.Vertical);
		MarginStart = MarginEnd = MarginBottom = MARGIN;
		Append (topBox);
		Append (moreBox);
		Append (value_slider);
		Append (opacity_slider);

		palette.PrimaryColorChanged += (_, _) => HandlePaletteChanged (isPrimary: true);
		palette.SecondaryColorChanged += (_, _) => HandlePaletteChanged (isPrimary: false);

		LoadColor ();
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

		if (isPrimary == target.IsPrimary && !is_updating) {
			current_color = current_color.WithColor (TargetColor);
			UpdateView ();
		}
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
		if (hex_focus.ContainsFocus && Color.FromHex (hex_entry.GetText ().Trim ()) is Color color)
			SetCurrentColor (current_color.WithColor (color));
	}

	private void SwapColors ()
	{
		Color primary = palette.PrimaryColor;
		palette.SetColor (true, palette.SecondaryColor, addToRecent: false);
		palette.SetColor (false, primary, addToRecent: false);
	}

	private void AddToPalette ()
	{
		Palette colors = palette.CurrentPalette;

		if (colors.Colors.Contains (current_color.Color))
			return;

		colors.Resize (colors.Colors.Count + 1);
		colors.SetColor (colors.Colors.Count - 1, current_color.Color);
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

		if (!hex_focus.ContainsFocus)
			hex_entry.SetText (color.ToHex (addAlpha: color.A < 1));
	}
}
