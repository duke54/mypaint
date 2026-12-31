/////////////////////////////////////////////////////////////////////////////////
// Paint.NET                                                                   //
// Copyright (C) dotPDN LLC, Rick Brewster, Tom Jackson, and contributors.     //
// Portions Copyright (C) Microsoft Corporation. All Rights Reserved.          //
// See license-pdn.txt for full licensing and attribution details.             //
//                                                                             //
// Ported to Pinta by: Jonathan Pobst <monkey@jpobst.com>                      //
/////////////////////////////////////////////////////////////////////////////////

// Additional code:
// 
// FloodTool.cs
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
using System.Collections.Generic;
using Gtk;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// Base class for the tools that use an area of similar colors. The origin, the tolerance and
/// the other values can be changed until the user finishes the operation.
/// </summary>
public abstract class FloodTool : BaseTool
{
	private readonly IWorkspaceService workspace;
	private readonly OriginHandle handle;

	// The state of the current mouse operation.
	private bool is_dragging;
	private bool is_creating;
	private MouseButton drag_button;
	private PointD drag_start;
	private FloodRegion? region_before_drag;

	private bool is_updating_toolbar;

	protected FloodTool (IServiceProvider services) : base (services)
	{
		workspace = services.GetService<IWorkspaceService> ();
		handle = new OriginHandle (workspace);
	}

	public override IEnumerable<IToolHandle> Handles => [handle];
	public override bool HasUnfinishedChanges => CurrentRegion is not null;

	/// <summary>
	/// The region that can still be changed, or null.
	/// </summary>
	private protected abstract FloodRegion? CurrentRegion { get; }

	/// <summary>
	/// The area that can be filled, or null for the whole image.
	/// </summary>
	private protected abstract RectangleI? GetLimit (Document document);

	/// <summary>
	/// Whether the Ctrl key temporarily uses the colors of the whole image.
	/// </summary>
	private protected virtual bool SamplesImageWithControlKey => false;

	/// <summary>
	/// Starts a new operation. It isn't added to the history yet.
	/// </summary>
	private protected abstract void Begin (Document document, FloodRegion region, ToolMouseEventArgs e);

	/// <summary>
	/// Updates the image. The change isn't added to the history yet.
	/// </summary>
	private protected abstract void Update (FloodRegion region);

	/// <summary>
	/// Adds the last changes to the history.
	/// </summary>
	/// <param name="text">The text for the history, or null for the text of a new operation.</param>
	/// <param name="before">The region before the changes, or null for a new operation.</param>
	private protected abstract void AddHistoryItem (string? text, FloodRegion? before, string? mergeKey);

	/// <summary>
	/// Ends the current operation, whose result is already part of the image.
	/// </summary>
	private protected abstract void Finish ();

	#region Mouse and keyboard

	protected override void OnMouseDown (Document document, ToolMouseEventArgs e)
	{
		if (is_dragging || e.MouseButton is not (MouseButton.Left or MouseButton.Right))
			return;

		if (handle.ContainsPoint (e.PointDouble) && CurrentRegion is not null) {
			StartDragging (e, isCreating: false);
			return;
		}

		FinishEditing ();

		if (!IsValidOrigin (document, e.Point))
			return;

		FloodRegion region = new () {
			Origin = e.Point,
			IsContiguous = IsContiguousMode && !e.IsShiftPressed,
			Tolerance = ToleranceSlider.GetValue (),
			UsesImage = UsesImage || (SamplesImageWithControlKey && e.IsControlPressed),
		};

		Begin (document, region, e);
		ShowHandle ();
		StartDragging (e, isCreating: true);
	}

	private void StartDragging (ToolMouseEventArgs e, bool isCreating)
	{
		is_dragging = true;
		is_creating = isCreating;
		drag_button = e.MouseButton;
		drag_start = e.PointDouble;
		region_before_drag = CurrentRegion;
	}

	private bool IsValidOrigin (Document document, PointI point)
	{
		if (point.X < 0 || point.Y < 0 || point.X >= document.ImageSize.Width || point.Y >= document.ImageSize.Height)
			return false;

		return GetLimit (document) is not RectangleI limit || limit.Contains (point);
	}

	protected override void OnMouseMove (Document document, ToolMouseEventArgs e)
	{
		if (!is_dragging) {
			SetCursor (handle.ContainsPoint (e.PointDouble) ? GdkExtensions.CursorFromName (Pinta.Resources.StandardCursors.Move) : DefaultCursor);
			return;
		}

		if (region_before_drag is null || CurrentRegion is not FloodRegion region)
			return;

		PointD movement = e.PointDouble - drag_start;

		PointI origin = new (
			region_before_drag.Origin.X + (int) Math.Round (movement.X),
			region_before_drag.Origin.Y + (int) Math.Round (movement.Y));

		if (origin == region.Origin || !IsValidOrigin (document, origin))
			return;

		Update (region with { Origin = origin });
		ShowHandle ();
	}

	protected override void OnMouseUp (Document document, ToolMouseEventArgs e)
	{
		if (!is_dragging || e.MouseButton != drag_button)
			return;

		is_dragging = false;

		if (is_creating)
			AddHistoryItem (text: null, before: null, mergeKey: null);
		else if (region_before_drag is not null && region_before_drag != CurrentRegion)
			AddHistoryItem (Translations.GetString ("Move Origin"), region_before_drag, mergeKey: null);

		region_before_drag = null;
	}

	protected override bool OnKeyDown (Document document, ToolKeyEventArgs e)
	{
		if (is_dragging)
			return true;

		switch (e.Key.Value) {
			case Gdk.Constants.KEY_Return:
			case Gdk.Constants.KEY_KP_Enter:
			case Gdk.Constants.KEY_Escape:
				if (CurrentRegion is null)
					return false;
				FinishEditing ();
				return true;
		}

		return base.OnKeyDown (document, e);
	}

	protected override void OnCommit (Document? document)
		=> FinishEditing ();

	protected override void OnDeactivated (Document? document, BaseTool? newTool)
	{
		base.OnDeactivated (document, newTool);
		FinishEditing ();
	}

	#endregion

	#region Editing

	/// <summary>
	/// Shows the handle at the origin of the current region.
	/// </summary>
	private protected void ShowHandle ()
	{
		if (!workspace.HasOpenDocuments)
			return;

		RectangleI changedWindowArea = handle.Active ? handle.GetInvalidateRect () : RectangleI.Zero;

		handle.Active = CurrentRegion is not null;

		if (CurrentRegion is FloodRegion region) {
			handle.Position = region.Origin;
			changedWindowArea = changedWindowArea.Union (handle.GetInvalidateRect ());
		}

		workspace.ActiveDocument.Workspace.InvalidateWindowRect (changedWindowArea);
	}

	private protected void FinishEditing ()
	{
		bool wasDragging = is_dragging;
		is_dragging = false;

		if (CurrentRegion is null)
			return;

		// The mouse button can still be pressed if the user changes the tool with the keyboard.
		if (wasDragging && is_creating)
			AddHistoryItem (text: null, before: null, mergeKey: null);

		region_before_drag = null;

		Finish ();
		ShowHandle ();
	}

	/// <summary>
	/// Changes the region that is being edited, if there is one.
	/// </summary>
	private void ChangeRegion (string text, string mergeKey, Func<FloodRegion, FloodRegion> change)
	{
		if (is_updating_toolbar || is_dragging || CurrentRegion is not FloodRegion before)
			return;

		FloodRegion after = change (before);

		if (before == after)
			return;

		Update (after);
		AddHistoryItem (text, before, mergeKey);
	}

	#endregion

	#region Toolbar

	private Label? mode_label;
	private ToolBarDropDownButton? mode_button;
	private Separator? mode_separator;
	private Label? tolerance_label;
	private Scale? tolerance_slider;
	private Separator? sampling_separator;
	private Label? sampling_label;
	private ToolBarDropDownButton? sampling_button;

	private bool IsContiguousMode => ModeDropDown.SelectedItem.GetTagOrDefault (true);
	private bool UsesImage => SamplingDropDown.SelectedItem.GetTagOrDefault (false);

	private Scale ToleranceSlider => tolerance_slider ??= CreateToleranceSlider ();
	private ToolBarDropDownButton ModeDropDown => mode_button ??= CreateModeDropDown ();
	private ToolBarDropDownButton SamplingDropDown => sampling_button ??= CreateSamplingDropDown ();

	protected override void OnBuildToolBar (Gtk.Box tb)
	{
		base.OnBuildToolBar (tb);

		tb.Append (mode_label ??= Label.New (string.Format (" {0}: ", Translations.GetString ("Flood Mode"))));
		tb.Append (ModeDropDown);
		tb.Append (mode_separator ??= GtkExtensions.CreateToolBarSeparator ());
		tb.Append (tolerance_label ??= Label.New (string.Format (" {0}: ", Translations.GetString ("Tolerance"))));
		tb.Append (ToleranceSlider);
		tb.Append (sampling_separator ??= GtkExtensions.CreateToolBarSeparator ());
		tb.Append (sampling_label ??= Label.New (string.Format (" {0}: ", Translations.GetString ("Sampling"))));
		tb.Append (SamplingDropDown);
	}

	private Scale CreateToleranceSlider ()
	{
		Scale result = GtkExtensions.CreateToolBarSlider (0, 100, 1, Settings.GetSetting (SettingNames.FloodToolFillTolerance (this), 0));

		result.OnValueChanged += (_, _) => ChangeRegion (
			Translations.GetString ("Change Tolerance"),
			"tolerance",
			region => region with { Tolerance = result.GetValue () });

		return result;
	}

	private ToolBarDropDownButton CreateModeDropDown ()
	{
		ToolBarDropDownButton result = new ();

		result.AddItem (Translations.GetString ("Contiguous"), Pinta.Resources.Icons.ToolFreeformShape, true);
		result.AddItem (Translations.GetString ("Global"), Pinta.Resources.Icons.HelpWebsite, false);

		result.SelectedIndex = Settings.GetSetting (SettingNames.FloodToolFillMode (this), 0);

		result.SelectedItemChanged += (_, _) => ChangeRegion (
			Translations.GetString ("Change Flood Mode"),
			"flood-mode",
			region => region with { IsContiguous = IsContiguousMode });

		return result;
	}

	private ToolBarDropDownButton CreateSamplingDropDown ()
	{
		ToolBarDropDownButton result = new (showLabel: true);

		// The order has to match the option "sample-source" in ToolDefaults.
		result.AddItem (Translations.GetString ("Layer"), Pinta.Resources.Icons.LayerMergeDown, false);
		result.AddItem (Translations.GetString ("Image"), Pinta.Resources.Icons.ResizeCanvasBase, true);

		result.SelectedIndex = Settings.GetSetting (SettingNames.FloodToolSampling (this), 0);

		result.SelectedItemChanged += (_, _) => ChangeRegion (
			Translations.GetString ("Change Sampling"),
			"sampling",
			region => region with { UsesImage = UsesImage });

		return result;
	}

	/// <summary>
	/// Changes the toolbar without a change of the current region.
	/// </summary>
	private protected void UpdateToolBar (FloodRegion region, System.Action? updateOther = null)
	{
		is_updating_toolbar = true;

		try {
			ToleranceSlider.SetValue (region.Tolerance);
			ModeDropDown.SelectedIndex = region.IsContiguous ? 0 : 1;
			SamplingDropDown.SelectedIndex = region.UsesImage ? 1 : 0;
			updateOther?.Invoke ();
		} finally {
			is_updating_toolbar = false;
		}
	}

	private protected bool IsUpdatingToolBar => is_updating_toolbar;

	protected override void OnSaveSettings (ISettingsService settings)
	{
		base.OnSaveSettings (settings);

		if (mode_button is not null)
			settings.PutSetting (SettingNames.FloodToolFillMode (this), mode_button.SelectedIndex);
		if (tolerance_slider is not null)
			settings.PutSetting (SettingNames.FloodToolFillTolerance (this), (int) tolerance_slider.GetValue ());
		if (sampling_button is not null)
			settings.PutSetting (SettingNames.FloodToolSampling (this), sampling_button.SelectedIndex);
	}

	#endregion
}
