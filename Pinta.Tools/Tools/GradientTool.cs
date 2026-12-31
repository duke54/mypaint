//
// GradientTool.cs
//
// Author:
//       Olivier Dufour <olivier.duff@gmail.com>
//
// Copyright (c) 2010 Olivier Dufour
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
using System.Collections.Generic;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// Fills the selection with a gradient. The gradient can be changed until it is finished.
/// </summary>
public sealed class GradientTool : BaseTool, IDrawingEditor<GradientDrawing>
{
	/// <summary>
	/// Shorter movements of the mouse are clicks. The distance is independent of the zoom level.
	/// </summary>
	private const double MINIMUM_DRAG_DISTANCE = 2;

	private readonly IToolService tools;
	private readonly IWorkspaceService workspace;
	private readonly IPaletteService palette;

	private readonly LineHandle handle;

	/// <summary>
	/// The gradient that is being edited.
	/// </summary>
	private sealed class Editor
	{
		public required Document Document { get; init; }

		/// <summary>
		/// The content of the layer without the gradient.
		/// </summary>
		public required Cairo.ImageSurface Original { get; init; }

		/// <summary>
		/// The original content of the area that is covered by the gradient, for the history.
		/// </summary>
		public required LayerBackground? Background { get; init; }

		public required GradientDrawing Drawing { get; set; }
	}

	private Editor? editor;
	private DrawingHistoryItem<GradientDrawing>? last_history_item;

	// The state of the current mouse operation.
	private bool is_dragging;
	private bool has_moved;
	private MouseButton drag_button;
	private PointD drag_start;
	private GradientDrawing? drawing_before_drag;

	private bool is_updating_toolbar;

	public GradientTool (IServiceProvider services) : base (services)
	{
		tools = services.GetService<IToolService> ();
		workspace = services.GetService<IWorkspaceService> ();
		palette = services.GetService<IPaletteService> ();

		handle = new LineHandle (workspace);

		palette.PrimaryColorChanged += (_, _) => UpdateColors ();
		palette.SecondaryColorChanged += (_, _) => UpdateColors ();
	}

	public override string Name => Translations.GetString ("Gradient");
	public override string Icon => Pinta.Resources.Icons.ToolGradient;
	public override string StatusBarText => Translations.GetString (
		"Click and drag to draw a gradient from the primary to the secondary color. Use the right mouse button to swap the colors, and hold Shift to constrain the angle." +
		"\nDrag a handle to change the gradient, or right-click a handle to swap the colors. Press Enter to finish.");
	public override Gdk.Key ShortcutKey => new (Gdk.Constants.KEY_G);
	public override Gdk.Cursor DefaultCursor => Gdk.Cursor.NewFromTexture (Resources.GetIcon ("Cursor.Gradient.png"), 9, 18, null);
	public override int Priority => 23;
	protected override bool ShowAlphaBlendingButton => true;
	public override IEnumerable<IToolHandle> Handles => [handle];

	#region Mouse and keyboard

	protected override void OnMouseDown (Document document, ToolMouseEventArgs e)
	{
		if (is_dragging || e.MouseButton is not (MouseButton.Left or MouseButton.Right))
			return;

		if (!handle.BeginDrag (e.PointDouble))
			FinishEditing ();

		is_dragging = true;
		has_moved = false;
		drag_button = e.MouseButton;
		drag_start = e.PointDouble;
		drawing_before_drag = editor?.Drawing;
	}

	protected override void OnMouseMove (Document document, ToolMouseEventArgs e)
	{
		if (!is_dragging) {
			UpdateCursorAndHandle (e.PointDouble, document);
			return;
		}

		if (!has_moved) {

			PointD distance = document.Workspace.CanvasPointToView (e.PointDouble) - document.Workspace.CanvasPointToView (drag_start);

			if (distance.X * distance.X + distance.Y * distance.Y < MINIMUM_DRAG_DISTANCE * MINIMUM_DRAG_DISTANCE)
				return;

			has_moved = true;

			if (editor is null) {
				editor = CreateEditor (document, CreateDrawing (drag_start));
				document.Workspace.InvalidateWindowRect (handle.StartNewLine (drag_start));
			}
		}

		if (editor is null)
			return;

		RectangleI dirty = handle.Drag (e.PointDouble, constrainAngle: e.IsShiftPressed);
		document.Workspace.InvalidateWindowRect (dirty);

		UpdateDrawing (editor, editor.Drawing with { Start = handle.StartPosition, End = handle.EndPosition });
	}

	protected override void OnMouseUp (Document document, ToolMouseEventArgs e)
	{
		if (!is_dragging || e.MouseButton != drag_button)
			return;

		is_dragging = false;
		handle.EndDrag ();

		if (editor is not null) {
			if (has_moved) {
				string text =
					drawing_before_drag is null
					? Name
					: Translations.GetString ("Move Gradient");

				AddHistoryItem (editor, text, drawing_before_drag, mergeKey: null);
			} else if (drag_button == MouseButton.Right) {
				ChangeDrawing (Translations.GetString ("Swap Colors"), null, drawing => drawing with { IsReversed = !drawing.IsReversed });
			}
		}

		drawing_before_drag = null;
		UpdateCursorAndHandle (e.PointDouble, document);
	}

	protected override bool OnKeyDown (Document document, ToolKeyEventArgs e)
	{
		if (is_dragging)
			return true;

		switch (e.Key.Value) {
			case Gdk.Constants.KEY_Return:
			case Gdk.Constants.KEY_KP_Enter:
			case Gdk.Constants.KEY_Escape:
				if (editor is null)
					return false;
				FinishEditing ();
				return true;
		}

		return base.OnKeyDown (document, e);
	}

	private void UpdateCursorAndHandle (PointD canvasPoint, Document document)
	{
		Gdk.Cursor? cursor = handle.UpdateHoverHandle (canvasPoint, out RectangleI dirty);
		SetCursor (cursor ?? DefaultCursor);
		document.Workspace.InvalidateWindowRect (dirty);
	}

	#endregion

	#region Editing

	/// <summary>
	/// Creates a drawing from the values in the toolbar.
	/// </summary>
	private GradientDrawing CreateDrawing (PointD start)
		=> new () {
			Type = GradientDropDown.SelectedItem.GetTagOrDefault (GradientType.Linear),
			RepeatMode = RepeatModeDropDown.SelectedItem.GetTagOrDefault (GradientRepeatMode.None),
			ColorMode = ColorModeDropDown.SelectedItem.GetTagOrDefault (GradientColorMode.Color),
			Start = start,
			End = start,
			PrimaryColor = palette.PrimaryColor,
			SecondaryColor = palette.SecondaryColor,
			IsReversed = drag_button == MouseButton.Right,
			BlendMode = BlendMode,
		};

	/// <summary>
	/// The layer must not contain the gradient yet.
	/// </summary>
	private static Editor CreateEditor (Document document, GradientDrawing drawing, LayerBackground? background = null)
	{
		Cairo.ImageSurface layer = document.Layers.CurrentUserLayer.Surface;
		RectangleI area = document.GetSelectedBounds (canvasOnly: true);

		if (background is null && !area.IsEmpty)
			background = new LayerBackground (layer, area);

		return new Editor {
			Document = document,
			Original = layer.Clone (),
			Background = background,
			Drawing = drawing,
		};
	}

	/// <summary>
	/// Replaces the drawing on the layer.
	/// </summary>
	private static void UpdateDrawing (Editor editor, GradientDrawing drawing)
	{
		editor.Drawing = drawing;

		if (editor.Background is not null)
			drawing.Draw (editor.Document, editor.Original, editor.Background.Area);
	}

	/// <summary>
	/// Changes the gradient that is being edited, if there is one.
	/// </summary>
	private void ChangeDrawing (string historyText, string? mergeKey, Func<GradientDrawing, GradientDrawing> change)
	{
		if (editor is null || is_updating_toolbar || is_dragging)
			return;

		GradientDrawing before = editor.Drawing;
		GradientDrawing after = change (before);

		if (before == after)
			return;

		UpdateDrawing (editor, after);
		AddHistoryItem (editor, historyText, before, mergeKey);
	}

	private void AddHistoryItem (Editor editor, string text, GradientDrawing? before, string? mergeKey)
	{
		if (editor.Drawing == before)
			return;

		DocumentHistory history = editor.Document.History;

		if (mergeKey is not null && last_history_item?.MergeKey == mergeKey && history.Current == last_history_item) {
			last_history_item.After = editor.Drawing;
			return;
		}

		last_history_item = new DrawingHistoryItem<GradientDrawing> (
			Icon,
			text,
			this,
			editor.Document.Layers.CurrentUserLayerIndex,
			before,
			editor.Drawing,
			editor.Background,
			mergeKey);

		history.PushNewItem (last_history_item);
	}

	/// <summary>
	/// Ends the editing of the gradient. It is already part of the layer, so nothing else has to be changed.
	/// </summary>
	private void FinishEditing ()
	{
		is_dragging = false;
		drawing_before_drag = null;
		last_history_item = null;
		handle.EndDrag ();

		if (editor is null)
			return;

		Document document = editor.Document;
		editor = null;

		RectangleI dirty = handle.ComputeInvalidateRect ();
		handle.Active = false;

		if (workspace.HasOpenDocuments && workspace.ActiveDocument == document)
			document.Workspace.InvalidateWindowRect (dirty);
	}

	void IDrawingEditor<GradientDrawing>.Restore (int layerIndex, LayerBackground? background, GradientDrawing? drawing)
	{
		Document document = workspace.ActiveDocument;

		FinishEditing ();

		if (drawing is not null) {
			tools.SetCurrentTool (this);

			if (document.Layers.CurrentUserLayerIndex != layerIndex)
				document.Layers.SetCurrentUserLayer (layerIndex);
		}

		if (background is not null) {
			background.CopyTo (document.Layers[layerIndex].Surface);
			document.Workspace.Invalidate (background.Area);
		}

		if (drawing is null)
			return;

		editor = CreateEditor (document, drawing, background);
		UpdateDrawing (editor, drawing);
		ShowInToolBar (drawing);

		RectangleI dirty = handle.ApplyData (drawing.Start, drawing.End, active: true);
		document.Workspace.InvalidateWindowRect (dirty);
	}

	public override bool HasUnfinishedChanges => editor is not null;

	protected override void OnCommit (Document? document)
		=> FinishEditing ();

	protected override void OnDeactivated (Document? document, BaseTool? newTool)
		=> FinishEditing ();

	#endregion

	#region Toolbar

	private Gtk.Label? gradient_label;
	private ToolBarDropDownButton? gradient_button;
	private Gtk.Separator? repeat_mode_separator;
	private Gtk.Label? repeat_mode_label;
	private ToolBarDropDownButton? repeat_mode_button;
	private Gtk.Separator? color_mode_separator;
	private Gtk.Label? color_mode_label;
	private ToolBarDropDownButton? color_mode_button;

	private ToolBarDropDownButton GradientDropDown => gradient_button ??= CreateGradientDropDown ();
	private ToolBarDropDownButton RepeatModeDropDown => repeat_mode_button ??= CreateRepeatModeDropDown ();
	private ToolBarDropDownButton ColorModeDropDown => color_mode_button ??= CreateColorModeDropDown ();

	protected override void OnBuildToolBar (Gtk.Box tb)
	{
		base.OnBuildToolBar (tb);

		tb.Append (gradient_label ??= CreateLabel (Translations.GetString ("Gradient")));
		tb.Append (GradientDropDown);
		tb.Append (repeat_mode_separator ??= GtkExtensions.CreateToolBarSeparator ());
		tb.Append (repeat_mode_label ??= CreateLabel (Translations.GetString ("Repeat")));
		tb.Append (RepeatModeDropDown);
		tb.Append (color_mode_separator ??= GtkExtensions.CreateToolBarSeparator ());
		tb.Append (color_mode_label ??= CreateLabel (Translations.GetString ("Mode")));
		tb.Append (ColorModeDropDown);
	}

	private static Gtk.Label CreateLabel (string text)
		=> Gtk.Label.New ($" {text}: ");

	private ToolBarDropDownButton CreateGradientDropDown ()
	{
		ToolBarDropDownButton result = new ();

		// The settings contain the index, so new types have to be added at the end.
		result.AddItem (Translations.GetString ("Linear Gradient"), Pinta.Resources.Icons.GradientLinear, GradientType.Linear);
		result.AddItem (Translations.GetString ("Linear Reflected Gradient"), Pinta.Resources.Icons.GradientLinearReflected, GradientType.LinearReflected);
		result.AddItem (Translations.GetString ("Linear Diamond Gradient"), Pinta.Resources.Icons.GradientDiamond, GradientType.Diamond);
		result.AddItem (Translations.GetString ("Radial Gradient"), Pinta.Resources.Icons.GradientRadial, GradientType.Radial);
		result.AddItem (Translations.GetString ("Conical Gradient"), Pinta.Resources.Icons.GradientConical, GradientType.Conical);
		result.AddItem (Translations.GetString ("Spiral Gradient (Clockwise)"), Pinta.Resources.Icons.GradientSpiralClockwise, GradientType.SpiralClockwise);
		result.AddItem (Translations.GetString ("Spiral Gradient (Counterclockwise)"), Pinta.Resources.Icons.GradientSpiralCounterclockwise, GradientType.SpiralCounterclockwise);

		result.SelectedIndex = Settings.GetSetting (SettingNames.GRADIENT_TYPE, 0);

		result.SelectedItemChanged += (_, _) => ChangeDrawing (
			Translations.GetString ("Change Gradient Type"),
			"type",
			drawing => drawing with { Type = result.SelectedItem.GetTagOrDefault (GradientType.Linear) });

		return result;
	}

	private ToolBarDropDownButton CreateRepeatModeDropDown ()
	{
		ToolBarDropDownButton result = new ();

		result.AddItem (Translations.GetString ("No Repeat"), Pinta.Resources.Icons.GradientRepeatNone, GradientRepeatMode.None);
		result.AddItem (Translations.GetString ("Repeat Wrapped"), Pinta.Resources.Icons.GradientRepeatWrapped, GradientRepeatMode.Wrapped);
		result.AddItem (Translations.GetString ("Repeat Reflected"), Pinta.Resources.Icons.GradientRepeatReflected, GradientRepeatMode.Reflected);

		result.SelectedIndex = Settings.GetSetting (SettingNames.GRADIENT_REPEAT_MODE, 0);

		result.SelectedItemChanged += (_, _) => ChangeDrawing (
			Translations.GetString ("Change Repeat Mode"),
			"repeat",
			drawing => drawing with { RepeatMode = result.SelectedItem.GetTagOrDefault (GradientRepeatMode.None) });

		return result;
	}

	private ToolBarDropDownButton CreateColorModeDropDown ()
	{
		ToolBarDropDownButton result = new ();

		result.AddItem (Translations.GetString ("Color Mode"), Pinta.Resources.Icons.ColorModeColor, GradientColorMode.Color);
		result.AddItem (Translations.GetString ("Transparency Mode"), Pinta.Resources.Icons.ColorModeTransparency, GradientColorMode.Transparency);

		result.SelectedIndex = Settings.GetSetting (SettingNames.GRADIENT_COLOR_MODE, 0);

		result.SelectedItemChanged += (_, _) => ChangeDrawing (
			Translations.GetString ("Change Color Mode"),
			"mode",
			drawing => drawing with { ColorMode = result.SelectedItem.GetTagOrDefault (GradientColorMode.Color) });

		return result;
	}

	protected override void OnBlendModeChanged ()
		=> ChangeDrawing (Translations.GetString ("Change Blend Mode"), "blending", drawing => drawing with { BlendMode = BlendMode });

	private void UpdateColors ()
	{
		ChangeDrawing (Translations.GetString ("Change Color"), "color", drawing => drawing with {
			PrimaryColor = palette.PrimaryColor,
			SecondaryColor = palette.SecondaryColor,
		});
	}

	/// <summary>
	/// Shows the values of a restored gradient in the toolbar.
	/// </summary>
	private void ShowInToolBar (GradientDrawing drawing)
	{
		is_updating_toolbar = true;

		try {
			// The order of the items is the same as in the enumerations.
			GradientDropDown.SelectedIndex = (int) drawing.Type;
			RepeatModeDropDown.SelectedIndex = (int) drawing.RepeatMode;
			ColorModeDropDown.SelectedIndex = (int) drawing.ColorMode;
			BlendMode = drawing.BlendMode;
		} finally {
			is_updating_toolbar = false;
		}
	}

	protected override void OnSaveSettings (ISettingsService settings)
	{
		base.OnSaveSettings (settings);

		if (gradient_button is not null)
			settings.PutSetting (SettingNames.GRADIENT_TYPE, gradient_button.SelectedIndex);

		if (repeat_mode_button is not null)
			settings.PutSetting (SettingNames.GRADIENT_REPEAT_MODE, repeat_mode_button.SelectedIndex);

		if (color_mode_button is not null)
			settings.PutSetting (SettingNames.GRADIENT_COLOR_MODE, color_mode_button.SelectedIndex);
	}

	#endregion
}
