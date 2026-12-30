using System;
using System.Collections.Immutable;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// The toolbar items for selections with a fixed ratio or a fixed size.
/// </summary>
internal sealed class SelectionConstraintBox
{
	internal const int DEFAULT_RATIO_WIDTH = 4;
	internal const int DEFAULT_RATIO_HEIGHT = 3;
	internal const int DEFAULT_SIZE = 100;
	internal const int MAXIMUM = 65535;

	/// <summary>
	/// The names of <see cref="RectangleConstraintMode"/>.
	/// </summary>
	internal static ImmutableArray<string> ModeLabels => [
		Translations.GetString ("Any Size"),
		Translations.GetString ("Fixed Ratio"),
		Translations.GetString ("Fixed Size"),
	];

	private static readonly ImmutableArray<string> mode_icons = [
		Pinta.Resources.Icons.SelectionSizeAny,
		Pinta.Resources.Icons.SelectionSizeRatio,
		Pinta.Resources.Icons.SelectionSizeFixed,
	];

	private readonly string setting_prefix;

	private readonly Gtk.Separator separator;
	private readonly ToolBarDropDownButton mode_button;
	private readonly Gtk.Label width_label;
	private readonly Gtk.Label height_label;
	private readonly Gtk.SpinButton width_spin;
	private readonly Gtk.SpinButton height_spin;
	private readonly Gtk.Button swap_button;

	// The values for the ratio and for the size are independent of each other.
	private (int Width, int Height) ratio;
	private (int Width, int Height) size;
	private bool is_updating;

	public SelectionConstraintBox (ISettingsService settings, string settingPrefix)
	{
		setting_prefix = settingPrefix;

		ratio = (
			settings.GetSetting (SettingNames.SelectionConstraintRatio (settingPrefix, "width"), DEFAULT_RATIO_WIDTH),
			settings.GetSetting (SettingNames.SelectionConstraintRatio (settingPrefix, "height"), DEFAULT_RATIO_HEIGHT));

		size = (
			settings.GetSetting (SettingNames.SelectionConstraintSize (settingPrefix, "width"), DEFAULT_SIZE),
			settings.GetSetting (SettingNames.SelectionConstraintSize (settingPrefix, "height"), DEFAULT_SIZE));

		separator = GtkExtensions.CreateToolBarSeparator ();

		mode_button = new ToolBarDropDownButton (showLabel: true);

		for (int i = 0; i < ModeLabels.Length; i++)
			mode_button.AddItem (ModeLabels[i], mode_icons[i]);

		mode_button.SelectedIndex = settings.GetSetting (SettingNames.SelectionConstraintMode (settingPrefix), 0);

		width_label = Gtk.Label.New ($" {Translations.GetString ("Width")}: ");
		height_label = Gtk.Label.New ($" {Translations.GetString ("Height")}: ");
		width_spin = GtkExtensions.CreateToolBarSpinButton (1, MAXIMUM, 1, 1);
		height_spin = GtkExtensions.CreateToolBarSpinButton (1, MAXIMUM, 1, 1);

		swap_button = Gtk.Button.NewFromIconName (Pinta.Resources.Icons.SelectionSwapSize);
		swap_button.TooltipText = Translations.GetString ("Swap width and height");
		swap_button.AddCssClass (AdwaitaStyles.Flat);

		mode_button.SelectedItemChanged += (_, _) => UpdateWidgets ();
		width_spin.OnValueChanged += (_, _) => StoreValues ();
		height_spin.OnValueChanged += (_, _) => StoreValues ();
		swap_button.OnClicked += (_, _) => SwapValues ();

		UpdateWidgets ();
	}

	private RectangleConstraintMode Mode => (RectangleConstraintMode) mode_button.SelectedIndex;

	public RectangleConstraint Constraint => Mode switch {
		RectangleConstraintMode.FixedRatio => new (Mode, ratio.Width, ratio.Height),
		RectangleConstraintMode.FixedSize => new (Mode, size.Width, size.Height),
		_ => RectangleConstraint.None,
	};

	public void AddTo (Gtk.Box toolbar)
	{
		toolbar.Append (separator);
		toolbar.Append (mode_button);
		toolbar.Append (width_label);
		toolbar.Append (width_spin);
		toolbar.Append (swap_button);
		toolbar.Append (height_label);
		toolbar.Append (height_spin);
	}

	private void UpdateWidgets ()
	{
		RectangleConstraint constraint = Constraint;
		bool isVisible = constraint.Mode != RectangleConstraintMode.None;

		foreach (Gtk.Widget widget in (ReadOnlySpan<Gtk.Widget>) [width_label, width_spin, swap_button, height_label, height_spin])
			widget.Visible = isVisible;

		if (!isVisible)
			return;

		is_updating = true;
		width_spin.Value = constraint.Width;
		height_spin.Value = constraint.Height;
		is_updating = false;
	}

	private void StoreValues ()
	{
		if (is_updating)
			return;

		(int, int) values = (width_spin.GetValueAsInt (), height_spin.GetValueAsInt ());

		if (Mode == RectangleConstraintMode.FixedRatio)
			ratio = values;
		else
			size = values;
	}

	private void SwapValues ()
	{
		if (Mode == RectangleConstraintMode.FixedRatio)
			ratio = (ratio.Height, ratio.Width);
		else
			size = (size.Height, size.Width);

		UpdateWidgets ();
	}

	public void OnSaveSettings (ISettingsService settings)
	{
		settings.PutSetting (SettingNames.SelectionConstraintMode (setting_prefix), mode_button.SelectedIndex);
		settings.PutSetting (SettingNames.SelectionConstraintRatio (setting_prefix, "width"), ratio.Width);
		settings.PutSetting (SettingNames.SelectionConstraintRatio (setting_prefix, "height"), ratio.Height);
		settings.PutSetting (SettingNames.SelectionConstraintSize (setting_prefix, "width"), size.Width);
		settings.PutSetting (SettingNames.SelectionConstraintSize (setting_prefix, "height"), size.Height);
	}
}
