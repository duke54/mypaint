//
// MagicWandTool.cs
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
using Cairo;
using Gtk;
using Pinta.Core;

namespace Pinta.Tools;

public sealed class MagicWandTool : FloodTool
{
	private readonly IToolService tools;
	private readonly IWorkspaceService workspace;

	private Document? document;
	private WandSelection? selection;
	private WandHistoryItem? last_history_item;

	/// <summary>
	/// The whole image, which is only created if it is needed.
	/// </summary>
	private ImageSurface? image;

	public MagicWandTool (IServiceProvider services) : base (services)
	{
		tools = services.GetService<IToolService> ();
		workspace = services.GetService<IWorkspaceService> ();
	}

	public override Gdk.Key ShortcutKey => new (Gdk.Constants.KEY_S);
	public override string Name => Translations.GetString ("Magic Wand Select");
	public override string Icon => Pinta.Resources.Icons.ToolSelectMagicWand;
	public override string StatusBarText => Translations.GetString (
		"Click to select a region of similar color. Hold Shift to select all similar pixels." +
		"\nDrag the handle to move the origin, or change the tolerance. Press Enter to finish.");
	public override Gdk.Cursor DefaultCursor => Gdk.Cursor.NewFromTexture (Resources.GetIcon ("Cursor.MagicWand.png"), 21, 10, null);
	public override int Priority => 17;
	public override bool IsSelectionTool => true;

	private protected override FloodRegion? CurrentRegion => selection?.Region;

	// The new selection can be larger than the current one.
	private protected override RectangleI? GetLimit (Document document) => null;

	protected override void OnBuildToolBar (Gtk.Box tb)
	{
		base.OnBuildToolBar (tb);

		tb.Append (SelectionSeparator);

		workspace.SelectionHandler.BuildToolbar (tb, Settings);
	}

	private protected override void Begin (Document document, FloodRegion region, ToolMouseEventArgs e)
	{
		this.document = document;

		Update (new WandSelection {
			Region = region,
			Mode = workspace.SelectionHandler.DetermineCombineMode (e),
			LayerIndex = document.Layers.CurrentUserLayerIndex,
			Original = document.Selection.Clone (),
		});
	}

	private protected override void Update (FloodRegion region)
	{
		if (selection is not null)
			Update (selection with { Region = region });
	}

	private void Update (WandSelection newSelection)
	{
		if (document is null)
			return;

		selection = newSelection;

		ImageSurface source = newSelection.Region.UsesImage
			? image ??= document.GetFlattenedImage ()
			: document.Layers[newSelection.LayerIndex].Surface;

		BitMask pixels = newSelection.Region.FindPixels (source, limit: null, out RectangleI area);
		var polygons = DocumentSelection.ConvertToPolygons (pixels.CreatePolygonSet (area.ToDouble (), PointI.Zero));

		document.PreviousSelection = newSelection.Original.Clone ();
		SelectionModeHandler.PerformSelectionMode (document, newSelection.Mode, polygons);
		document.Workspace.Invalidate ();
	}

	private protected override void AddHistoryItem (string? text, FloodRegion? before, string? mergeKey)
	{
		if (selection is null || document is null)
			return;

		if (mergeKey is not null && last_history_item?.MergeKey == mergeKey && document.History.Current == last_history_item) {
			last_history_item.After = selection;
			return;
		}

		last_history_item = new WandHistoryItem (
			this,
			text ?? Name,
			before is null ? null : selection with { Region = before },
			selection,
			mergeKey);

		document.History.PushNewItem (last_history_item);
	}

	private protected override void Finish ()
	{
		document = null;
		selection = null;
		image = null;
		last_history_item = null;
	}

	/// <summary>
	/// Shows the state before or after a history item.
	/// </summary>
	/// <param name="original">The selection without the operation.</param>
	/// <param name="newSelection">The operation that can be edited afterwards, or null if there is none.</param>
	internal void Restore (DocumentSelection original, WandSelection? newSelection)
	{
		FinishEditing ();

		if (newSelection is null) {
			workspace.ActiveDocument.Selection = original.Clone ();
			workspace.Invalidate ();
			return;
		}

		tools.SetCurrentTool (this);

		document = workspace.ActiveDocument;
		Update (newSelection);
		UpdateToolBar (newSelection.Region);
		ShowHandle ();
	}

	protected override void OnSaveSettings (ISettingsService settings)
	{
		base.OnSaveSettings (settings);

		workspace.SelectionHandler.OnSaveSettings (settings);
	}

	private Separator? selection_sep;
	private Separator SelectionSeparator => selection_sep ??= GtkExtensions.CreateToolBarSeparator ();
}

/// <summary>
/// All values that determine the result of the magic wand.
/// </summary>
internal sealed record WandSelection
{
	public required FloodRegion Region { get; init; }
	public required CombineMode Mode { get; init; }

	/// <summary>
	/// The layer that is used if the region doesn't use the whole image.
	/// </summary>
	public required int LayerIndex { get; init; }

	/// <summary>
	/// The selection before the operation.
	/// </summary>
	public required DocumentSelection Original { get; init; }
}

/// <summary>
/// The start or the change of an operation of the magic wand. It can be edited again after an undo or a redo.
/// </summary>
internal sealed class WandHistoryItem : BaseHistoryItem
{
	private readonly MagicWandTool tool;
	private readonly WandSelection? before;

	public WandHistoryItem (MagicWandTool tool, string text, WandSelection? before, WandSelection after, string? mergeKey)
		: base (tool.Icon, text)
	{
		this.tool = tool;
		this.before = before;
		After = after;
		MergeKey = mergeKey;
	}

	public override bool CausesDirty => false;

	/// <summary>
	/// Successive changes with the same key are combined to one item.
	/// </summary>
	public string? MergeKey { get; }

	public WandSelection After { get; set; }

	public override void Undo ()
		=> tool.Restore (After.Original, before);

	public override void Redo ()
		=> tool.Restore (After.Original, After);
}
