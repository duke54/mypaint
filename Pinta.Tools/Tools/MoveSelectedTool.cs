//
// MoveSelectedTool.cs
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
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Tools;

public sealed class MoveSelectedTool : BaseTransformTool
{
	private MovePixelsHistoryItem? hist;
	private DocumentSelection? original_selection;
	private readonly Matrix original_transform = CairoExtensions.CreateIdentityMatrix ();

	private readonly SystemManager system_manager;
	private readonly IWorkspaceService workspace;

	public MoveSelectedTool (IServiceProvider services) : base (services)
	{
		system_manager = services.GetService<SystemManager> ();
		workspace = services.GetService<IWorkspaceService> ();
	}

	public override string Name => Translations.GetString ("Move Pixels");
	public override string Icon => Pinta.Resources.Icons.ToolMove;
	// Translators: {0} is 'Ctrl', or a platform-specific key such as 'Command' on macOS.
	public override string StatusBarText => Translations.GetString (
		"Drag the selection to move its content, drag the handles to resize it, or drag next to the selection or with the right mouse button to rotate it. Hold {0} to use a copy." +
		"\nHold Shift to keep the proportions or to rotate in steps, and Alt to resize from the center." +
		"\nUse the arrow keys to move the content by a single pixel, or together with {0} by 10 pixels.",
		system_manager.CtrlLabel ());

	public override Gdk.Cursor DefaultCursor => Gdk.Cursor.NewFromTexture (Resources.GetIcon (Pinta.Resources.Icons.ToolMoveCursor), 0, 0, null);
	public override Gdk.Key ShortcutKey => new (Gdk.Constants.KEY_M);
	public override int Priority => 7;

	protected override bool ShowSelectionQualityButton => true;

	#region Toolbar

	private Gtk.Label? sampling_label;
	private ToolBarDropDownButton? sampling_drop_down;

	private ToolBarDropDownButton SamplingDropDown => sampling_drop_down ??= CreateSamplingDropDown ();

	private TransformSampling Sampling => TransformSamplingExtensions.All[SamplingDropDown.SelectedIndex];

	private ToolBarDropDownButton CreateSamplingDropDown ()
	{
		ToolBarDropDownButton result = new (showLabel: true);

		foreach (TransformSampling sampling in TransformSamplingExtensions.All)
			result.AddItem (sampling.GetLabel (), Pinta.Resources.Icons.ToolMove);

		result.SelectedIndex = Settings.GetSetting (
			SettingNames.MOVE_PIXELS_SAMPLING,
			TransformSamplingExtensions.All.IndexOf (TransformSampling.Bicubic));

		result.SelectedItemChanged += (_, _) => {
			if (workspace.HasOpenDocuments)
				workspace.ActiveDocument.Layers.SelectionSampling = Sampling;
		};

		return result;
	}

	protected override void OnBuildToolBar (Gtk.Box tb)
	{
		base.OnBuildToolBar (tb);

		tb.Append (sampling_label ??= Gtk.Label.New ($" {Translations.GetString ("Sampling")}: "));
		tb.Append (SamplingDropDown);
	}

	protected override void OnSaveSettings (ISettingsService settings)
	{
		base.OnSaveSettings (settings);

		if (sampling_drop_down is not null)
			settings.PutSetting (SettingNames.MOVE_PIXELS_SAMPLING, sampling_drop_down.SelectedIndex);
	}

	#endregion

	protected override RectangleD GetSourceRectangle (Document document)
		=> document.Selection.GetBounds ();

	protected override bool UsesImageWithoutSelection => true;

	protected override void OnActivated (Document? document)
	{
		base.OnActivated (document);

		if (document is not null)
			document.Layers.SelectionSampling = Sampling;
	}

	protected override bool OnKeyDown (Document document, ToolKeyEventArgs e)
	{
		if (e.Key.Value is Gdk.Constants.KEY_Return or Gdk.Constants.KEY_KP_Enter && document.Layers.ShowSelectionLayer) {
			document.FinishSelection ();
			return true;
		}

		return base.OnKeyDown (document, e);
	}

	protected override void OnStartTransform (Document document, bool copy)
	{
		base.OnStartTransform (document, copy);

		// The document could have been opened after the tool was selected.
		document.Layers.SelectionSampling = Sampling;

		// If there is no selection, select the whole image.
		if (document.Selection.SelectionPolygons.Count == 0) {
			RectangleD imageBounds = new (0, 0, document.ImageSize.Width, document.ImageSize.Height);
			document.Selection.CreateRectangleSelection (imageBounds);
		}

		original_selection = document.Selection.Clone ();
		original_transform.InitMatrix (document.Layers.SelectionLayer.Transform);

		hist = new MovePixelsHistoryItem (Icon, Name, document);
		hist.TakeSnapshot (!document.Layers.ShowSelectionLayer, copy);

		if (document.Layers.ShowSelectionLayer) {

			// Leave a copy of the content that has already been moved.
			if (copy)
				document.DrawSelectionLayer ();

		} else {
			// Copy the selection to the temp layer
			document.Layers.CreateSelectionLayer ();
			document.Layers.ShowSelectionLayer = true;
			// Use same BlendMode, Opacity and Visibility for SelectionLayer
			document.Layers.SelectionLayer.BlendMode = document.Layers.CurrentUserLayer.BlendMode;
			document.Layers.SelectionLayer.Opacity = document.Layers.CurrentUserLayer.Opacity;
			document.Layers.SelectionLayer.Hidden = document.Layers.CurrentUserLayer.Hidden;

			ImageSurface surf = document.Layers.CurrentUserLayer.Surface;
			CopySelectedPixels (document, surf, document.Layers.SelectionLayer.Surface);

			if (!copy) {
				using Context surf_ctx = new (surf);
				document.Selection.Clip (surf_ctx);
				surf_ctx.Operator = Cairo.Operator.Clear;
				surf_ctx.Paint ();
			}
		}

		document.Workspace.Invalidate ();
	}

	/// <summary>
	/// Copies all pixels that are at least partially selected. The pixels at the edge are copied completely,
	/// because the selection layer is always limited to the selection when it is drawn.
	/// </summary>
	private static void CopySelectedPixels (Document document, ImageSurface source, ImageSurface destination)
	{
		RectangleI bounds = document.GetSelectedBounds (canvasOnly: true);

		if (bounds.IsEmpty)
			return;

		using ImageSurface mask = new (Format.A8, source.Width, source.Height);

		using (Context g = new (mask)) {
			document.Selection.Clip (g);
			g.Paint ();
		}

		mask.Flush ();
		source.Flush ();
		destination.Flush ();

		int stride = mask.Stride;

		Parallel.For (bounds.Top, bounds.Bottom + 1, y => {

			ReadOnlySpan<byte> maskRow = mask.GetData ().Slice (y * stride, source.Width);
			ReadOnlySpan<ColorBgra> sourceRow = source.GetReadOnlyPixelData ().Slice (y * source.Width, source.Width);
			Span<ColorBgra> destinationRow = destination.GetPixelData ().Slice (y * destination.Width, destination.Width);

			for (int x = bounds.Left; x <= bounds.Right; x++)
				if (maskRow[x] != 0)
					destinationRow[x] = sourceRow[x];
		});

		destination.MarkDirty ();
	}

	protected override void OnUpdateTransform (Document document, Matrix transform)
	{
		base.OnUpdateTransform (document, transform);

		document.Selection = original_selection!.Transform (transform); // NRT - Set in OnStartTransform
		document.Selection.Visible = true;

		document.Layers.SelectionLayer.Transform.InitMatrix (original_transform);
		document.Layers.SelectionLayer.Transform.Multiply (transform);

		document.Workspace.Invalidate ();
	}

	protected override void OnFinishTransform (Document document, Matrix transform)
	{
		base.OnFinishTransform (document, transform);

		// Also transform the base selection used for the various select modes.
		var prev_selection = document.PreviousSelection;
		document.PreviousSelection = prev_selection.Transform (transform);

		if (hist != null)
			document.History.PushNewItem (hist);

		hist = null;
		original_selection = null;
		original_transform.InitIdentity ();
	}

	public override bool HasUnfinishedChanges
		=> workspace.HasOpenDocuments && workspace.ActiveDocument.Layers.ShowSelectionLayer;

	protected override void OnCommit (Document? document)
	{
		document?.FinishSelection ();
	}

	protected override void OnDeactivated (Document? document, BaseTool? newTool)
	{
		base.OnDeactivated (document, newTool);

		document?.FinishSelection ();
	}
}
