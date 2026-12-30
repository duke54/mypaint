// 
// FreeformShapeTool.cs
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
using Cairo;
using Gtk;
using Pinta.Core;

namespace Pinta.Tools;

public sealed class FreeformShapeTool : BaseBrushTool
{
	private PointI? last_point = null;

	private Path? path;
	private Color fill_color;
	private Color outline_color;

	private readonly DashPatternBox dash_p_box = new ();

	private string dash_pattern = "-";

	public FreeformShapeTool (IServiceProvider services) : base (services) { }

	public override string Name => Translations.GetString ("Freeform Shape");
	public override string Icon => Pinta.Resources.Icons.ToolFreeformShape;
	public override string StatusBarText => Translations.GetString ("Left click to draw with primary color, right click to draw with secondary color.");
	public override Gdk.Cursor DefaultCursor => Gdk.Cursor.NewFromTexture (Resources.GetIcon ("Cursor.FreeformShape.png"), 9, 18, null);
	public override Gdk.Key ShortcutKey => new (Gdk.Constants.KEY_O);
	public override int Priority => 49;

	// The Tools window only contains the tools of Paint.NET.
	public override bool IsShownInToolBox => false;
	protected override bool ShowAlphaBlendingButton => true;
	protected override bool ShowFillPatternButton => true;

	protected override void OnBuildToolBar (Box tb)
	{
		base.OnBuildToolBar (tb);

		tb.Append (Separator);
		tb.Append (FillLabel);
		tb.Append (FillDropDown);

		// TODO: This could be cleaner.
		// This will only return an item on the first setup so we only add the handler once.
		var dash_pattern_box = dash_p_box.SetupToolbar (tb);

		if (dash_pattern_box != null) {
			dash_pattern_box.GetEntry ().SetText (Settings.GetSetting (SettingNames.FREEFORM_SHAPE_DASH_PATTERN, "-"));

			dash_pattern_box.OnChanged += (_, _) => {
				dash_pattern = dash_pattern_box.GetActiveText ()!;
			};
		}
	}

	protected override void OnMouseDown (Document document, ToolMouseEventArgs e)
	{
		surface_modified = false;
		undo_surface = document.Layers.CurrentUserLayer.Surface.Clone ();
		path = null;

		document.Layers.ToolLayer.Clear ();
		document.Layers.ToolLayer.BlendMode = BlendMode ?? Core.BlendMode.Normal;
		document.Layers.ToolLayer.Hidden = false;
	}

	protected override void OnMouseMove (Document document, ToolMouseEventArgs e)
	{
		if (e.IsLeftMousePressed) {
			outline_color = Palette.PrimaryColor;
			fill_color = Palette.SecondaryColor;
		} else if (e.IsRightMousePressed) {
			outline_color = Palette.SecondaryColor;
			fill_color = Palette.PrimaryColor;
		} else {
			last_point = null;
			return;
		}

		var x = e.Point.X;
		var y = e.Point.Y;

		if (!last_point.HasValue) {
			last_point = e.Point;
			return;
		}

		if (document.Workspace.PointInCanvas (e.PointDouble))
			surface_modified = true;

		document.Layers.ToolLayer.Clear ();

		using Context g = document.CreateClippedToolContext ();
		g.Antialias = UseAntialiasing ? Antialias.Subpixel : Antialias.None;

		g.SetDashFromString (dash_pattern, BrushWidth);

		if (path != null) {
			g.AppendPath (path);
		} else {
			g.MoveTo (x, y);
		}

		g.LineTo (x, y);

		path = g.CopyPath ();

		DrawShape (g);

		document.Workspace.Invalidate ();

		last_point = new PointI (x, y);
	}

	private void DrawShape (Context g)
	{
		g.ClosePath ();
		g.LineWidth = BrushWidth;
		g.FillRule = FillRule.EvenOdd;

		ToolFill outline = new (outline_color, fill_color, FillPattern);
		ToolFill fill = new (fill_color, outline_color, FillPattern);

		if (FillShape && StrokeShape) {
			fill.SetAsSource (g);
			g.FillPreserve ();
			outline.SetAsSource (g);
			g.Stroke ();
		} else if (FillShape) {
			outline.SetAsSource (g);
			g.FillPreserve ();
			g.Stroke ();
		} else {
			outline.SetAsSource (g);
			g.Stroke ();
		}
	}

	protected override void OnMouseUp (Document document, ToolMouseEventArgs e)
	{
		Layer toolLayer = document.Layers.ToolLayer;

		if (BlendMode is null) {

			// The shape replaces the content of the layer, also where it is translucent.
			using Context g = document.CreateClippedContext ();
			g.Antialias = UseAntialiasing ? Antialias.Subpixel : Antialias.None;
			g.Operator = Operator.Source;
			g.SetDashFromString (dash_pattern, BrushWidth);

			if (path != null)
				g.AppendPath (path);

			DrawShape (g);

		} else {
			using Context g = new (document.Layers.CurrentUserLayer.Surface);
			toolLayer.Draw (g);
		}

		path = null;
		toolLayer.Clear ();
		toolLayer.Hidden = true;
		toolLayer.BlendMode = Core.BlendMode.Normal;

		if (surface_modified && undo_surface != null)
			document.History.PushNewItem (new SimpleHistoryItem (Icon, Name, undo_surface, document.Layers.CurrentUserLayerIndex));

		undo_surface = null;
		surface_modified = false;

		document.Workspace.Invalidate ();
	}

	protected override void OnSaveSettings (ISettingsService settings)
	{
		base.OnSaveSettings (settings);

		if (fill_button is not null)
			settings.PutSetting (SettingNames.FREEFORM_SHAPE_FILL_TYPE, fill_button.SelectedIndex);
		if (dash_p_box?.ComboBox is not null)
			settings.PutSetting (SettingNames.FREEFORM_SHAPE_DASH_PATTERN, dash_p_box.ComboBox.ComboBox.GetActiveText ()!);
	}

	private bool StrokeShape => FillDropDown.SelectedItem.GetTagOrDefault (0) % 2 == 0;
	private bool FillShape => FillDropDown.SelectedItem.GetTagOrDefault (0) >= 1;

	private Label? fill_label;
	private ToolBarDropDownButton? fill_button;
	private Separator? fill_sep;

	private Separator Separator => fill_sep ??= GtkExtensions.CreateToolBarSeparator ();
	private Label FillLabel => fill_label ??= Label.New (string.Format (" {0}: ", Translations.GetString ("Fill Style")));
	private ToolBarDropDownButton FillDropDown {
		get {
			if (fill_button == null) {
				fill_button = new ToolBarDropDownButton ();

				fill_button.AddItem (Translations.GetString ("Outline Shape"), Pinta.Resources.Icons.FillStyleOutline, 0);
				fill_button.AddItem (Translations.GetString ("Fill Shape"), Pinta.Resources.Icons.FillStyleFill, 1);
				fill_button.AddItem (Translations.GetString ("Fill and Outline Shape"), Pinta.Resources.Icons.FillStyleOutlineFill, 2);

				fill_button.SelectedIndex = Settings.GetSetting (SettingNames.FREEFORM_SHAPE_FILL_TYPE, 0);
			}

			return fill_button;
		}
	}
}
