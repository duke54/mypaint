// 
// PaintBrushTool.cs
//  
// Author:
//       Jonathan Pobst <monkey@jpobst.com>
// 
// Copyright (c) 2010 Jonathan Pobst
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
using System.Linq;
using Cairo;
using Gtk;
using Pinta.Core;
using Pinta.Tools.Brushes;

namespace Pinta.Tools;

public sealed class PaintBrushTool : BaseBrushTool
{
	private readonly IPaintBrushService brushes;

	private BasePaintBrush? default_brush;
	private BasePaintBrush? active_brush;
	private PointI? last_point = PointI.Zero;
	private uint? open_repeating_draw_id;

	/// <summary>
	/// The blend mode of the current stroke, or null if it replaces the content of the layer.
	/// </summary>
	private BlendMode? stroke_blend_mode = Core.BlendMode.Normal;

	public PaintBrushTool (IServiceProvider services) : base (services)
	{
		brushes = services.GetService<IPaintBrushService> ();

		default_brush = brushes.FirstOrDefault ();
		active_brush = default_brush;

		brushes.BrushAdded += (_, _) => RebuildBrushComboBox ();
		brushes.BrushRemoved += (_, _) => RebuildBrushComboBox ();
	}

	public override string Name => Translations.GetString ("Paintbrush");
	public override string Icon => Pinta.Resources.Icons.ToolPaintBrush;
	public override string StatusBarText => Translations.GetString ("Left click to draw with primary color, right click to draw with secondary color.");
	public override bool CursorChangesOnZoom => true;
	public override Gdk.Key ShortcutKey => new (Gdk.Constants.KEY_B);
	public override int Priority => 21;
	protected override bool ShowAlphaBlendingButton => true;
	protected override bool ShowTipOptions => true;
	protected override bool ShowFillPatternButton => true;

	public override Gdk.Cursor DefaultCursor {
		get {
			var icon = GdkExtensions.CreateIconWithShape ("Cursor.Paintbrush.png",
							CursorShape.Ellipse, BrushWidth, 8, 24,
							out var iconOffsetX, out var iconOffsetY);

			return Gdk.Cursor.NewFromTexture (icon, iconOffsetX, iconOffsetY, null);
		}
	}

	protected override void OnBuildToolBar (Box tb)
	{
		base.OnBuildToolBar (tb);

		tb.Append (Separator);

		tb.Append (BrushLabel);
		tb.Append (BrushComboBox);
	}

	protected override void OnMouseDown (Document document, ToolMouseEventArgs e)
	{
		// If a stroke is being drawn already, ignore any additional buttons.
		if (mouse_button != MouseButton.None)
			return;

		if (!UsesBrushTip) {
			document.Layers.ToolLayer.Clear ();
			document.Layers.ToolLayer.BlendMode = BlendMode ?? Core.BlendMode.Normal;
			document.Layers.ToolLayer.Hidden = false;
		}

		stroke_blend_mode = BlendMode;

		base.OnMouseDown (document, e);

		if (!UsesBrushTip && stroke_blend_mode is null)
			document.Layers.ToolLayer.Opacity = GetPaletteColor ().A;

		active_brush?.DoMouseDown ();
	}

	/// <summary>
	/// The normal brush uses the options for the brush tip. All other brushes draw their own shapes.
	/// </summary>
	private bool UsesBrushTip => active_brush is PlainBrush;

	protected override void UpdateTipOptions ()
	{
		HardnessLabel.Sensitive = HardnessSpinButton.Sensitive = UsesBrushTip && UseAntialiasing;
		SpacingLabel.Sensitive = SpacingSpinButton.Sensitive = UsesBrushTip;
		PathSmoothingDropDown.Sensitive = PenPressureDropDown.Sensitive = UsesBrushTip;
		FillPatternLabel.Sensitive = FillPatternPicker.Sensitive = UsesBrushTip;
	}

	private Color GetPaletteColor ()
		=> mouse_button == MouseButton.Right ? Palette.SecondaryColor : Palette.PrimaryColor;

	private ToolFill GetFill ()
		=> mouse_button == MouseButton.Right
		? new (Palette.SecondaryColor, Palette.PrimaryColor, FillPattern)
		: new (Palette.PrimaryColor, Palette.SecondaryColor, FillPattern);

	protected override void OnBeginStroke (Document document)
	{
		if (UsesBrushTip)
			BeginStroke (document, stroke_blend_mode);
	}

	protected override void OnMouseMove (Document document, ToolMouseEventArgs e)
	{
		if (active_brush is null)
			return;

		if (mouse_button is not (MouseButton.Left or MouseButton.Right)) {
			last_point = null;
			return;
		}

		if (UsesBrushTip) {
			ToolFill fill = GetFill ();
			ContinueStroke (document, e, _ => fill.SetAsSource);
			return;
		}

		Color paletteColor = GetPaletteColor ();

		// TODO: also multiply color by pressure
		// If the content of the layer is replaced, the alpha value of the color is applied at the end of the stroke.
		Color strokeColor = paletteColor with {
			A = (stroke_blend_mode is null ? 1 : paletteColor.A) * active_brush.StrokeAlphaMultiplier,
		};

		if (!last_point.HasValue)
			last_point = e.Point;

		if (document.Workspace.PointInCanvas (e.PointDouble))
			surface_modified = true;

		var surf = document.Layers.ToolLayer.Surface;
		using Context g = document.CreateClippedToolContext ();

		g.Antialias = UseAntialiasing ? Antialias.Subpixel : Antialias.None;
		g.LineWidth = BrushWidth;
		g.LineJoin = LineJoin.Round;
		g.LineCap = LineCap.Round;
		g.SetSourceColor (strokeColor);

		BrushStrokeArgs strokeArgs = new (strokeColor, e.Point, last_point.Value);

		CancelRepeatingDraw ();
		var invalidate_rect = active_brush.DoMouseMove (g, surf, strokeArgs);

		// If we draw partially offscreen, Cairo gives us a bogus
		// dirty rectangle, so redraw everything.
		if (document.Workspace.IsPartiallyOffscreen (invalidate_rect))
			document.Workspace.Invalidate ();
		else
			document.Workspace.Invalidate (document.ClampToImageSize (invalidate_rect));

		if (active_brush.MillisecondsBeforeReapply != 0) {
			open_repeating_draw_id = GLib.Functions.TimeoutAdd (GLib.Constants.PRIORITY_DEFAULT, active_brush.MillisecondsBeforeReapply, () => {
				OnMouseMove (document, e);
				return true;
			});
		}
		last_point = e.Point;
	}

	protected override void OnMouseUp (Document document, ToolMouseEventArgs e)
	{
		CancelRepeatingDraw ();

		if (!UsesBrushTip && mouse_button != MouseButton.None) {
			using Context g = new (document.Layers.CurrentUserLayer.Surface);

			if (stroke_blend_mode is null) {
				document.Layers.ToolLayer.DrawWithOperator (g, Operator.DestOut);
				document.Layers.ToolLayer.DrawWithOperator (g, Operator.Add, GetPaletteColor ().A);
			} else {
				document.Layers.ToolLayer.Draw (g);
			}

			document.Layers.ToolLayer.Hidden = true;
			document.Layers.ToolLayer.BlendMode = Core.BlendMode.Normal;
			document.Layers.ToolLayer.Opacity = 1;
			document.Workspace.Invalidate ();
		}

		base.OnMouseUp (document, e);

		active_brush?.DoMouseUp ();
	}

	protected override void OnSaveSettings (ISettingsService settings)
	{
		base.OnSaveSettings (settings);

		if (brush_combo_box is not null)
			settings.PutSetting (SettingNames.PAINT_BRUSH_BRUSH, brush_combo_box.ComboBox.Active);
	}

	private Label? brush_label;
	private ToolBarComboBox? brush_combo_box;
	private Gtk.Separator? separator;

	private Gtk.Separator Separator => separator ??= GtkExtensions.CreateToolBarSeparator ();
	private Label BrushLabel => brush_label ??= Label.New (string.Format (" {0}:  ", Translations.GetString ("Type")));

	private ToolBarComboBox BrushComboBox {
		get {
			if (brush_combo_box is null) {
				brush_combo_box = new ToolBarComboBox (100, 0, false);
				brush_combo_box.ComboBox.OnChanged += (o, e) => {
					var brush_name = brush_combo_box.ComboBox.GetActiveText ();
					active_brush = brushes.SingleOrDefault (brush => brush.Name == brush_name) ?? default_brush;
					UpdateTipOptions ();
				};

				RebuildBrushComboBox ();

				var brush = Settings.GetSetting (SettingNames.PAINT_BRUSH_BRUSH, 0);

				if (brush < brush_combo_box.ComboBox.Model.IterNChildren (null))
					brush_combo_box.ComboBox.Active = brush;
			}

			return brush_combo_box;
		}
	}

	/// <summary>
	/// Rebuild the list of brushes.
	/// </summary>
	private void RebuildBrushComboBox ()
	{
		default_brush = brushes.FirstOrDefault ();

		BrushComboBox.ComboBox.RemoveAll ();

		foreach (var brush in brushes)
			BrushComboBox.ComboBox.AppendText (brush.Name);

		BrushComboBox.ComboBox.Active = 0;
	}

	private void CancelRepeatingDraw ()
	{
		if (open_repeating_draw_id != null) {
			GLib.Functions.SourceRemove (open_repeating_draw_id.Value);
			open_repeating_draw_id = null;
		}
	}

}
