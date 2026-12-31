// 
// BaseBrushTool.cs
//  
// Author:
//       Joseph Hillenbrand <joehillen@gmail.com>
// 
// Copyright (c) 2010 Joseph Hillenbrand
// 
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
// 
// The above copyright notice and this permission notice shall be included in
// all copies or substantial portions of the Software.
// 
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
// THE SOFTWARE.

using System;
using Cairo;
using Gtk;
using Pinta.Core;

namespace Pinta.Tools;

// This is a base class for brush type tools (paintbrush, eraser, etc)
public abstract class BaseBrushTool : BaseTool
{
	protected IPaletteService Palette { get; }

	protected ImageSurface? undo_surface;
	protected bool surface_modified;
	protected MouseButton mouse_button;

	internal const int DEFAULT_HARDNESS = 75;
	internal const int DEFAULT_SPACING = 15;
	internal const int MINIMUM_SPACING = 1;
	internal const int MAXIMUM_SPACING = 1000;

	/// <summary>
	/// The smallest distance between the points that determine a smooth path, in pixels of the screen.
	/// </summary>
	private const double SMOOTH_PATH_DISTANCE = 4;

	/// <summary>
	/// The thinnest line that a pen can draw with a low pressure, in pixels of the image.
	/// </summary>
	private const double MINIMUM_PEN_DIAMETER = 0.5;

	private LayerDrawing? stroke_drawing;
	private Func<StrokePoint, RectangleI>? continue_stroke;

	protected BaseBrushTool (IServiceProvider services) : base (services)
	{
		Palette = services.GetService<IPaletteService> ();

		BrushWidthSpinButton.TooltipText = Translations.GetString ("Change brush width. Shortcut keys: [ ]");
		// Change the cursor when the BrushWidth is changed.
		BrushWidthSpinButton.OnValueChanged += (_, _) => SetCursor (DefaultCursor);
	}

	protected override bool ShowAntialiasingButton => true;
	protected override bool ShowSelectionQualityButton => true;

	/// <summary>
	/// Whether the tool draws strokes with a brush tip that has a hardness and a spacing.
	/// </summary>
	protected virtual bool ShowTipOptions => false;

	/// <summary>
	/// The brush width that is used until the user chooses another one.
	/// </summary>
	protected virtual int InitialBrushWidth => DEFAULT_BRUSH_WIDTH;

	protected int BrushWidth {
		get => brush_width?.GetValueAsInt () ?? DEFAULT_BRUSH_WIDTH;
		set {
			if (brush_width is not null)
				brush_width.Value = value;
		}
	}

	protected override void OnBuildToolBar (Box tb)
	{
		base.OnBuildToolBar (tb);

		tb.Append (BrushWidthLabel);
		tb.Append (BrushWidthSpinButton);

		if (!ShowTipOptions)
			return;

		tb.Append (HardnessLabel);
		tb.Append (HardnessSpinButton);
		tb.Append (SpacingLabel);
		tb.Append (SpacingSpinButton);
		tb.Append (PathSmoothingDropDown);
		tb.Append (PenPressureDropDown);

		PenPressureDropDown.Visible = PenInput.IsAvailable;

		UpdateTipOptions ();
	}

	protected override void OnAntialiasingChanged ()
	{
		base.OnAntialiasingChanged ();
		UpdateTipOptions ();
	}

	/// <summary>
	/// Disables the items of the toolbar that have no effect.
	/// </summary>
	protected virtual void UpdateTipOptions ()
	{
		HardnessLabel.Sensitive = HardnessSpinButton.Sensitive = UseAntialiasing;
	}

	/// <summary>
	/// Starts a stroke on the current layer.
	/// </summary>
	/// <param name="blendMode">The blend mode, or null if the stroke replaces the content of the layer.</param>
	/// <param name="replacedPattern">If the stroke replaces the content, only these pixels are replaced. Null stands for all pixels.</param>
	protected void BeginStroke (Document document, BlendMode? blendMode, HatchPattern? replacedPattern = null)
	{
		stroke_drawing = new LayerDrawing (document, undo_surface!, blendMode) { ReplacedPattern = replacedPattern };

		BrushTip tip = new (
			Diameter: BrushWidth,
			Hardness: HardnessSpinButton.GetValue () / 100,
			Antialiasing: UseAntialiasing);

		BrushStroke stroke = new (stroke_drawing.Coverage, tip, SpacingSpinButton.GetValue () / 100);

		if (UsesSmoothPath) {
			// The distance is measured on the screen, so that small details can be drawn with a high zoom level.
			double minimumDistance = SMOOTH_PATH_DISTANCE / document.Workspace.Scale;
			SmoothBrushStroke smoothStroke = new (stroke_drawing.Coverage, stroke, minimumDistance);
			continue_stroke = smoothStroke.MoveTo;
		} else {
			continue_stroke = stroke.MoveTo;
		}
	}

	/// <summary>
	/// Continues the stroke to the position of the mouse pointer.
	/// </summary>
	/// <param name="getSource">
	/// Returns a method that sets the color or image of the stroke as the source of a context.
	/// It receives the area of the image that is drawn.
	/// </param>
	protected void ContinueStroke (Document document, ToolMouseEventArgs e, Func<RectangleI, Action<Context>> getSource)
	{
		if (continue_stroke is null || stroke_drawing is null)
			return;

		RectangleI area = continue_stroke (new (GetTipPosition (document, e), GetTipSize (e)));

		if (area.IsEmpty)
			return;

		stroke_drawing.UpdateLayer (area, getSource (area));
		surface_modified = true;
	}

	protected void EndStroke ()
	{
		continue_stroke = null;
		stroke_drawing = null;
	}

	/// <summary>
	/// A pen draws thin lines if the pressure is low. A mouse always uses the whole brush width.
	/// </summary>
	private double GetTipSize (ToolMouseEventArgs e)
		=> UsesPenPressure && e.PenPressure is double pressure
		? Math.Max (pressure, Math.Min (1, MINIMUM_PEN_DIAMETER / BrushWidth))
		: 1;

	/// <summary>
	/// The mouse position can only be precise if the pixels of the image are larger than the pixels of the screen.
	/// Otherwise, the brush tip is aligned with the pixels of the image, so that small tips have a clear shape.
	/// </summary>
	private PointD GetTipPosition (Document document, ToolMouseEventArgs e)
	{
		double scale = document.Workspace.Scale;

		if (UseAntialiasing && scale > 1) {
			double halfScreenPixel = 0.5 / scale;
			return new (e.PointDouble.X + halfScreenPixel, e.PointDouble.Y + halfScreenPixel);
		}

		double center = BrushWidth % 2 == 0 ? 0 : 0.5;
		return new (e.Point.X + center, e.Point.Y + center);
	}

	protected override void OnMouseDown (Document document, ToolMouseEventArgs e)
	{
		// If we are already drawing, ignore any additional mouse down events
		if (mouse_button != MouseButton.None)
			return;

		surface_modified = false;
		undo_surface = document.Layers.CurrentUserLayer.Surface.Clone ();
		mouse_button = e.MouseButton;

		OnBeginStroke (document);
		OnMouseMove (document, e);
	}

	/// <summary>
	/// Called when a mouse button is pressed, before the first point is drawn.
	/// </summary>
	protected virtual void OnBeginStroke (Document document)
	{
	}

	protected override void OnMouseUp (Document document, ToolMouseEventArgs e)
	{
		if (undo_surface != null && surface_modified) {
			document.History.PushNewItem (new SimpleHistoryItem (Icon, Name, undo_surface, document.Layers.CurrentUserLayerIndex));
		}

		EndStroke ();
		surface_modified = false;
		undo_surface = null;
		mouse_button = MouseButton.None;
	}

	protected override bool OnKeyDown (Document document, ToolKeyEventArgs e)
	{
		switch (e.Key.Value) {
			case Gdk.Constants.KEY_bracketleft:
				BrushWidth -= e.IsControlPressed ? 5 : 1;
				return true;
			case Gdk.Constants.KEY_bracketright:
				BrushWidth += e.IsControlPressed ? 5 : 1;
				return true;
		}

		return base.OnKeyDown (document, e);
	}

	protected override void OnSaveSettings (ISettingsService settings)
	{
		base.OnSaveSettings (settings);

		if (brush_width is not null)
			settings.PutSetting (SettingNames.BrushWidth (this), brush_width.GetValueAsInt ());

		if (hardness is not null)
			settings.PutSetting (SettingNames.BrushHardness (SettingsPrefix), hardness.GetValueAsInt ());

		if (spacing is not null)
			settings.PutSetting (SettingNames.BrushSpacing (SettingsPrefix), spacing.GetValueAsInt ());

		if (path_smoothing is not null)
			settings.PutSetting (SettingNames.PathSmoothing (SettingsPrefix), path_smoothing.SelectedIndex);

		if (pen_pressure is not null)
			settings.PutSetting (SettingNames.PenPressure (SettingsPrefix), pen_pressure.SelectedIndex);
	}

	private SpinButton? brush_width;
	private Label? brush_width_label;

	protected SpinButton BrushWidthSpinButton => brush_width ??= GtkExtensions.CreateToolBarSpinButton (1, 1e5, 1, Settings.GetSetting (SettingNames.BrushWidth (this), InitialBrushWidth));

	protected string SettingsPrefix => GetType ().Name.ToLowerInvariant ();

	private SpinButton? hardness;
	private Label? hardness_label;
	private SpinButton? spacing;
	private Label? spacing_label;

	protected Label HardnessLabel => hardness_label ??= Label.New (string.Format (" {0}: ", Translations.GetString ("Hardness")));
	protected SpinButton HardnessSpinButton => hardness ??= CreateTipSpinButton (
		0,
		100,
		SettingNames.BrushHardness (SettingsPrefix),
		DEFAULT_HARDNESS,
		Translations.GetString ("Hardness of the brush in percent. Low values make the edge softer. This requires antialiasing."));

	protected Label SpacingLabel => spacing_label ??= Label.New (string.Format (" {0}: ", Translations.GetString ("Spacing")));
	protected SpinButton SpacingSpinButton => spacing ??= CreateTipSpinButton (
		MINIMUM_SPACING,
		MAXIMUM_SPACING,
		SettingNames.BrushSpacing (SettingsPrefix),
		DEFAULT_SPACING,
		Translations.GetString ("Distance between the brush tips in percent of the brush width"));

	private ToolBarDropDownButton? path_smoothing;
	private ToolBarDropDownButton? pen_pressure;

	private bool UsesSmoothPath => PathSmoothingDropDown.SelectedItem.GetTagOrDefault (true);
	private bool UsesPenPressure => PenPressureDropDown.SelectedItem.GetTagOrDefault (true);

	protected ToolBarDropDownButton PathSmoothingDropDown {
		get {
			if (path_smoothing is null) {
				path_smoothing = new ToolBarDropDownButton ();
				path_smoothing.AddItem (Translations.GetString ("Smooth Path"), Pinta.Resources.Icons.PathSmooth, true);
				path_smoothing.AddItem (Translations.GetString ("Exact Path"), Pinta.Resources.Icons.PathExact, false);
				path_smoothing.SelectedIndex = Settings.GetSetting (SettingNames.PathSmoothing (SettingsPrefix), 0);
			}

			return path_smoothing;
		}
	}

	/// <summary>
	/// This is only visible if there is a pen.
	/// </summary>
	protected ToolBarDropDownButton PenPressureDropDown {
		get {
			if (pen_pressure is null) {
				pen_pressure = new ToolBarDropDownButton ();
				pen_pressure.AddItem (Translations.GetString ("Pen Pressure Changes the Brush Width"), Pinta.Resources.Icons.PenPressureEnabled, true);
				pen_pressure.AddItem (Translations.GetString ("Ignore Pen Pressure"), Pinta.Resources.Icons.PenPressureDisabled, false);
				pen_pressure.SelectedIndex = Settings.GetSetting (SettingNames.PenPressure (SettingsPrefix), 0);

				ToolBarDropDownButton button = pen_pressure;
				PenInput.BecameAvailable += (_, _) => button.Visible = true;
			}

			return pen_pressure;
		}
	}

	protected SpinButton CreateTipSpinButton (int minimum, int maximum, string setting, int defaultValue, string tooltip)
	{
		SpinButton result = GtkExtensions.CreateToolBarSpinButton (minimum, maximum, 1, Settings.GetSetting (setting, defaultValue));
		result.TooltipText = tooltip;
		return result;
	}

	protected Label BrushWidthLabel => brush_width_label ??= Label.New (string.Format (" {0}: ", Translations.GetString ("Brush width")));
}
