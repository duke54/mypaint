using System;
using System.Runtime.CompilerServices;
using Cairo;
using Gtk;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// Moves parts of a layer as if they were liquid.
/// </summary>
public sealed class LiquifyTool : BaseBrushTool
{
	private const int DEFAULT_STRENGTH = 50;

	/// <summary>
	/// The time between two steps, while the mouse button is pressed.
	/// </summary>
	private const uint STEP_MILLISECONDS = 30;

	/// <summary>
	/// The state of the layer after a stroke. It can be used as long as the stroke is the last change of the document,
	/// also after later changes were undone.
	/// </summary>
	private readonly ConditionalWeakTable<BaseHistoryItem, LiquifyState> finished_strokes = [];

	private LiquifyState? state;
	private ImageSurface? result;
	private PointD position;
	private uint timer_id;

	public LiquifyTool (IServiceProvider services) : base (services) { }

	public override string Name => Translations.GetString ("Liquify");
	public override string Icon => Pinta.Resources.Icons.ToolLiquify;
	public override string StatusBarText => Translations.GetString (
		"Drag to move parts of the image. Hold the mouse button to grow, shrink, twist or restore them." +
		"\nThe image can be restored until another change is made.");
	public override bool CursorChangesOnZoom => true;
	public override int Priority => 36;
	public override bool IsShownInToolBox => false;
	protected override bool ShowAntialiasingButton => false;
	protected override int InitialBrushWidth => 100;

	public override Gdk.Cursor DefaultCursor {
		get {
			Gdk.Texture icon = GdkExtensions.CreateIconWithShape ("Cursor.Crosshair.png", CursorShape.Ellipse, BrushWidth, 7, 7, out int x, out int y);
			return Gdk.Cursor.NewFromTexture (icon, x, y, null);
		}
	}

	private LiquifyMode Mode => ModeDropDown.SelectedItem.GetTagOrDefault (LiquifyMode.Push);
	private double Radius => Math.Max (1, BrushWidth / 2d);
	private double Strength => StrengthSpinButton.GetValue () / 100;

	protected override void OnBuildToolBar (Box tb)
	{
		tb.Append (ModeLabel);
		tb.Append (ModeDropDown);
		tb.Append (StrengthLabel);
		tb.Append (StrengthSpinButton);

		base.OnBuildToolBar (tb);
	}

	protected override void OnMouseDown (Document document, ToolMouseEventArgs e)
	{
		if (mouse_button != MouseButton.None || e.MouseButton != MouseButton.Left)
			return;

		UserLayer layer = document.Layers.CurrentUserLayer;
		mouse_button = e.MouseButton;
		surface_modified = false;
		undo_surface = layer.Surface.Clone ();
		result = layer.Surface.Clone ();
		position = e.PointDouble;

		state = document.History.Current is BaseHistoryItem last && finished_strokes.TryGetValue (last, out LiquifyState? finished) && finished.Layer == layer
			? finished.Clone ()
			: new (layer, undo_surface);

		if (Mode == LiquifyMode.Push)
			return;

		Step (document);
		timer_id = GLib.Functions.TimeoutAdd (GLib.Constants.PRIORITY_DEFAULT, STEP_MILLISECONDS, () => {
			Step (document);
			return true;
		});
	}

	private void Step (Document document)
	{
		if (state is not null)
			Show (document, state.Apply (Mode, position, Radius, Strength));
	}

	protected override void OnMouseMove (Document document, ToolMouseEventArgs e)
	{
		if (state is null)
			return;

		PointD start = position;
		position = e.PointDouble;

		if (Mode == LiquifyMode.Push)
			Show (document, state.Push (start, position, Radius, Strength));
	}

	private void Show (Document document, RectangleI area)
	{
		if (area.IsEmpty)
			return;

		state!.Render (result!, area);
		LayerDrawing.ShowResult (document, undo_surface!, result!, area, PointI.Zero);
		surface_modified = true;
	}

	protected override void OnMouseUp (Document document, ToolMouseEventArgs e)
	{
		if (state is null || e.MouseButton != mouse_button)
			return;

		StopTimer ();

		bool isModified = surface_modified;
		base.OnMouseUp (document, e);

		if (isModified && document.History.Current is BaseHistoryItem item)
			finished_strokes.Add (item, state);

		state = null;
		result = null;
	}

	protected override void OnDeactivated (Document? document, BaseTool? newTool)
	{
		StopTimer ();
		base.OnDeactivated (document, newTool);
	}

	private void StopTimer ()
	{
		if (timer_id == 0)
			return;

		GLib.Functions.SourceRemove (timer_id);
		timer_id = 0;
	}

	protected override void OnSaveSettings (ISettingsService settings)
	{
		base.OnSaveSettings (settings);

		if (mode is not null)
			settings.PutSetting (SettingNames.BrushMode (SettingsPrefix), mode.SelectedIndex);
		if (strength is not null)
			settings.PutSetting (SettingNames.BrushStrength (SettingsPrefix), strength.GetValueAsInt ());
	}

	private Label? mode_label;
	private ToolBarDropDownButton? mode;
	private Label? strength_label;
	private SpinButton? strength;

	private Label ModeLabel => mode_label ??= Label.New (string.Format (" {0}: ", Translations.GetString ("Mode")));

	private ToolBarDropDownButton ModeDropDown {
		get {
			if (mode is null) {
				mode = new ToolBarDropDownButton (showLabel: true);
				mode.AddItem (Translations.GetString ("Push"), Icon, LiquifyMode.Push);
				mode.AddItem (Translations.GetString ("Grow"), Icon, LiquifyMode.Grow);
				mode.AddItem (Translations.GetString ("Shrink"), Icon, LiquifyMode.Shrink);
				mode.AddItem (Translations.GetString ("Twist Clockwise"), Icon, LiquifyMode.TwistClockwise);
				mode.AddItem (Translations.GetString ("Twist Counterclockwise"), Icon, LiquifyMode.TwistCounterclockwise);
				mode.AddItem (Translations.GetString ("Restore"), Icon, LiquifyMode.Restore);
				mode.SelectedIndex = Settings.GetSetting (SettingNames.BrushMode (SettingsPrefix), 0);
			}

			return mode;
		}
	}

	private Label StrengthLabel => strength_label ??= Label.New (string.Format (" {0}: ", Translations.GetString ("Strength")));

	private SpinButton StrengthSpinButton => strength ??= CreateTipSpinButton (
		1,
		100,
		SettingNames.BrushStrength (SettingsPrefix),
		DEFAULT_STRENGTH,
		Translations.GetString ("Strength of the effect in percent"));
}
