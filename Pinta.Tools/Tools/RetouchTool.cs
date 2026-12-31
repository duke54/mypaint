using System;
using Cairo;
using Gtk;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// Changes the existing colors of a layer with a brush.
/// </summary>
public sealed class RetouchTool : BaseBrushTool
{
	private const int DEFAULT_STRENGTH = 50;

	private SmudgeStroke? smudge;
	private ImageSurface? smudge_result;
	private RetouchFilter filter = new (default, 0);

	public RetouchTool (IServiceProvider services) : base (services) { }

	public override string Name => Translations.GetString ("Retouch");
	public override string Icon => Pinta.Resources.Icons.ToolRetouch;
	public override string StatusBarText => Translations.GetString (
		"Paint over the image to smudge, blur, sharpen, lighten or darken it." +
		"\nPaint several times over the same area for a stronger effect.");
	public override bool CursorChangesOnZoom => true;
	public override int Priority => 34;
	public override bool IsShownInToolBox => false;
	protected override bool ShowTipOptions => true;
	protected override int InitialBrushWidth => 30;

	public override Gdk.Cursor DefaultCursor {
		get {
			Gdk.Texture icon = GdkExtensions.CreateIconWithShape ("Cursor.Crosshair.png", CursorShape.Ellipse, BrushWidth, 7, 7, out int x, out int y);
			return Gdk.Cursor.NewFromTexture (icon, x, y, null);
		}
	}

	private RetouchMode Mode => ModeDropDown.SelectedItem.GetTagOrDefault (RetouchMode.Smudge);

	protected override void OnBuildToolBar (Box tb)
	{
		tb.Append (ModeLabel);
		tb.Append (ModeDropDown);
		tb.Append (RangeDropDown);
		tb.Append (StrengthLabel);
		tb.Append (StrengthSpinButton);

		base.OnBuildToolBar (tb);
	}

	protected override void UpdateTipOptions ()
	{
		base.UpdateTipOptions ();

		// The colors can only be mixed evenly along the exact path, and with small distances.
		bool isSmudge = Mode == RetouchMode.Smudge;
		HardnessLabel.Sensitive = HardnessSpinButton.Sensitive = isSmudge || UseAntialiasing;
		SpacingLabel.Sensitive = SpacingSpinButton.Sensitive = !isSmudge;
		PathSmoothingDropDown.Sensitive = !isSmudge;
		PenPressureDropDown.Sensitive = !isSmudge;
		RangeDropDown.Visible = Mode is RetouchMode.Dodge or RetouchMode.Burn;
	}

	protected override void OnMouseDown (Document document, ToolMouseEventArgs e)
	{
		if (mouse_button != MouseButton.None || e.MouseButton != MouseButton.Left)
			return;

		double strength = StrengthSpinButton.GetValue () / 100;

		if (Mode == RetouchMode.Smudge) {
			ImageSurface layer = document.Layers.CurrentUserLayer.Surface;
			smudge = new (layer, e.PointDouble, BrushWidth, HardnessSpinButton.GetValue () / 100, strength);
			smudge_result = layer.Clone ();
		} else {
			filter = new (Mode, strength, RangeDropDown.SelectedItem.GetTagOrDefault (ToneRange.All));
		}

		base.OnMouseDown (document, e);
	}

	protected override void OnBeginStroke (Document document)
	{
		if (smudge is null)
			BeginStroke (document, blendMode: null);
	}

	protected override void OnMouseMove (Document document, ToolMouseEventArgs e)
	{
		if (mouse_button == MouseButton.None || undo_surface is not ImageSurface original)
			return;

		if (smudge is not null) {
			RectangleI changed = smudge.MoveTo (e.PointDouble, smudge_result!);
			if (changed.IsEmpty)
				return;
			LayerDrawing.ShowResult (document, original, smudge_result!, changed, PointI.Zero);
			surface_modified = true;
			return;
		}

		ContinueStroke (document, e, area => {
			ImageSurface result = filter.Render (original, area);
			return g => g.SetSourceSurface (result, area.X, area.Y);
		});
	}

	protected override void OnMouseUp (Document document, ToolMouseEventArgs e)
	{
		if (e.MouseButton != mouse_button)
			return;

		base.OnMouseUp (document, e);
		smudge = null;
		smudge_result = null;
	}

	protected override void OnSaveSettings (ISettingsService settings)
	{
		base.OnSaveSettings (settings);

		if (mode is not null)
			settings.PutSetting (SettingNames.BrushMode (SettingsPrefix), mode.SelectedIndex);
		if (range is not null)
			settings.PutSetting (SettingNames.ToneRange (SettingsPrefix), range.SelectedIndex);
		if (strength_spin_button is not null)
			settings.PutSetting (SettingNames.BrushStrength (SettingsPrefix), strength_spin_button.GetValueAsInt ());
	}

	private Label? mode_label;
	private ToolBarDropDownButton? mode;
	private ToolBarDropDownButton? range;
	private Label? strength_label;
	private SpinButton? strength_spin_button;

	private Label ModeLabel => mode_label ??= Label.New (string.Format (" {0}: ", Translations.GetString ("Mode")));

	private ToolBarDropDownButton ModeDropDown {
		get {
			if (mode is null) {
				mode = new ToolBarDropDownButton (showLabel: true);
				mode.AddItem (Translations.GetString ("Smudge"), Icon, RetouchMode.Smudge);
				mode.AddItem (Translations.GetString ("Blur"), Icon, RetouchMode.Blur);
				mode.AddItem (Translations.GetString ("Sharpen"), Icon, RetouchMode.Sharpen);
				mode.AddItem (Translations.GetString ("Dodge (Lighten)"), Icon, RetouchMode.Dodge);
				mode.AddItem (Translations.GetString ("Burn (Darken)"), Icon, RetouchMode.Burn);
				mode.SelectedIndex = Settings.GetSetting (SettingNames.BrushMode (SettingsPrefix), 0);
				mode.SelectedItemChanged += (_, _) => UpdateTipOptions ();
			}

			return mode;
		}
	}

	private ToolBarDropDownButton RangeDropDown {
		get {
			if (range is null) {
				range = new ToolBarDropDownButton (showLabel: true);
				range.AddItem (Translations.GetString ("All Tones"), Icon, ToneRange.All);
				range.AddItem (Translations.GetString ("Shadows"), Icon, ToneRange.Shadows);
				range.AddItem (Translations.GetString ("Midtones"), Icon, ToneRange.Midtones);
				range.AddItem (Translations.GetString ("Highlights"), Icon, ToneRange.Highlights);
				range.SelectedIndex = Settings.GetSetting (SettingNames.ToneRange (SettingsPrefix), 0);
			}

			return range;
		}
	}

	private Label StrengthLabel => strength_label ??= Label.New (string.Format (" {0}: ", Translations.GetString ("Strength")));

	private SpinButton StrengthSpinButton => strength_spin_button ??= CreateTipSpinButton (
		1,
		100,
		SettingNames.BrushStrength (SettingsPrefix),
		DEFAULT_STRENGTH,
		Translations.GetString ("Strength of the effect in percent"));
}
