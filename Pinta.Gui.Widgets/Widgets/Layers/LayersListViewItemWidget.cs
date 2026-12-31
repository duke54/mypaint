//
// HistoryTreeView.cs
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
using System.Linq;
using Cairo;
using GObject;
using Pinta.Core;

namespace Pinta.Gui.Widgets;

// GObject subclass for use with Gio.ListStore
[Subclass<GObject.Object>]
public sealed partial class LayersListViewItem
{
	private CanvasRenderer? canvas_renderer;

	// NRT - GObject requires a parameterless constructor, and these don't have simple defaults
	private readonly Document? document;
	public UserLayer? UserLayer { get; }

	public LayersListViewItem (
		Document doc,
		UserLayer userLayer
	)
		: this ()
	{
		document = doc;
		UserLayer = userLayer;
	}

	public string Label => UserLayer?.Name ?? string.Empty;
	public bool Visible => !UserLayer?.Hidden ?? false;

	public ImageSurface BuildThumbnail (
		int widthRequest,
		int heightRequest)
	{
		if (document is null || UserLayer is null)
			throw new InvalidOperationException ($"{nameof (LayersListViewItem)} is not initialized");

		List<Layer> layers = UserLayer.GetLayersToPaint ().ToList ();
		// For the current layer, show the selection layer too (e.g. when moving the selection's contents).
		if (UserLayer == document.Layers.CurrentUserLayer && document.Layers.ShowSelectionLayer)
			layers.Add (document.Layers.SelectionLayer);

		// Directly use the layer's surface if there isn't any blending required.
		if (layers.Count == 1) {
			ImageSurface layer = layers[0].Surface;
			int reduction = Math.Max (layer.Width / widthRequest, layer.Height / heightRequest) / 2;
			return reduction > 1 ? layer.CreateReducedSurface (reduction) : layer;
		}

		canvas_renderer ??= new CanvasRenderer (
			PintaCore.LivePreview,
			PintaCore.Workspace,
			enableLivePreview: false,
			enableBackgroundPattern: true);

		// The renderer uses the same scale in both directions.
		double scale = Math.Min (widthRequest / (double) document.ImageSize.Width, heightRequest / (double) document.ImageSize.Height);
		Size size = new (
			Math.Max (1, (int) (document.ImageSize.Width * scale)),
			Math.Max (1, (int) (document.ImageSize.Height * scale)));

		ImageSurface surface = CairoExtensions.CreateImageSurface (Format.Argb32, size.Width, size.Height);

		canvas_renderer.Initialize (document.ImageSize, size);
		canvas_renderer.Render (layers, surface, PointI.Zero);

		return surface;
	}

	public void HandleVisibilityToggled (bool visible)
	{
		if (document is null || UserLayer is null)
			throw new InvalidOperationException ($"{nameof (LayersListViewItem)} is not initialized");

		document.Layers.SetLayerVisibility (
			UserLayer,
			visible,
			autoSelectVisibleLayer: PintaCore.Preferences.AutoSelectVisibleLayer);
	}

	public event EventHandler? LayerModified;

	/// <summary>
	/// Signal that the layer has been modified.
	/// In the future this should be replaced by GObject properties and bindings.
	/// </summary>
	public void NotifyLayerModified ()
	{
		LayerModified?.Invoke (this, EventArgs.Empty);
	}
}

public sealed class LayersListViewItemWidget : Gtk.Box
{
	private static int transparent_pattern_brightness = -1;
	private static Pattern? transparent_pattern;

	private static Pattern GetTransparentPattern ()
	{
		int brightness = PintaCore.Preferences.CheckerboardBrightness;

		if (transparent_pattern is null || transparent_pattern_brightness != brightness) {
			transparent_pattern = CairoExtensions.CreateTransparentBackgroundPattern (8, brightness / 100.0);
			transparent_pattern_brightness = brightness;
		}

		return transparent_pattern;
	}

	private LayersListViewItem? item;
	private ImageSurface? thumbnail_surface;

	private readonly Gtk.DrawingArea item_thumbnail;
	private readonly Gtk.Label item_label;
	private readonly Gtk.CheckButton visible_button;

	public LayersListViewItemWidget ()
	{
		Gtk.DrawingArea itemThumbnail = Gtk.DrawingArea.New ();
		itemThumbnail.SetDrawFunc ((area, context, width, height) => DrawThumbnail (context, width, height));
		itemThumbnail.WidthRequest = 52;
		itemThumbnail.HeightRequest = 39;

		Gtk.Label itemLabel = Gtk.Label.New (string.Empty);
		itemLabel.Halign = Gtk.Align.Start;
		itemLabel.Hexpand = true;
		itemLabel.Ellipsize = Pango.EllipsizeMode.End;

		Gtk.CheckButton visibleButton = Gtk.CheckButton.New ();
		visibleButton.Halign = Gtk.Align.End;
		visibleButton.Hexpand = false;
		visibleButton.OnToggled += (_, _) => item?.HandleVisibilityToggled (visibleButton.Active);

		Gtk.GestureClick menuGesture = Gtk.GestureClick.New ();
		menuGesture.SetButton (Gdk.Constants.BUTTON_SECONDARY);
		menuGesture.OnPressed += MenuGesture_OnPressed;

		// The value is the index of the layer that is dragged.
		Gtk.DragSource dragSource = Gtk.DragSource.New ();
		dragSource.SetActions (Gdk.DragAction.Move);
		dragSource.OnPrepare += HandleDragPrepare;
		dragSource.OnDragBegin += HandleDragBegin;

		Gtk.DropTarget dropTarget = Gtk.DropTarget.New (GObject.Type.Int, Gdk.DragAction.Move);
		dropTarget.OnMotion += HandleDropMotion;
		dropTarget.OnLeave += (_, _) => ShowDropPosition (null);
		dropTarget.OnDrop += HandleDrop;

		// --- Initialization (Gtk.Widget)

		AddCssClass (CSS_CLASS);
		this.AddController (menuGesture);
		this.AddController (dragSource);
		this.AddController (dropTarget);

		// --- Initialization (Gtk.Box)

		Spacing = 6;

		SetOrientation (Gtk.Orientation.Horizontal);

		Append (itemThumbnail);
		Append (itemLabel);
		Append (visibleButton);

		// --- References to keep

		item_thumbnail = itemThumbnail;
		item_label = itemLabel;
		visible_button = visibleButton;
	}

	#region Dragging

	private const string CSS_CLASS = "layer-row";
	private const string DROP_ABOVE_CLASS = "drop-above";
	private const string DROP_BELOW_CLASS = "drop-below";

	private Gdk.ContentProvider? HandleDragPrepare (Gtk.DragSource sender, Gtk.DragSource.PrepareSignalArgs args)
	{
		if (item?.UserLayer is null || !PintaCore.Workspace.HasOpenDocuments)
			return null;

		DocumentLayers layers = PintaCore.Workspace.ActiveDocument.Layers;

		if (layers.Count () < 2)
			return null;

		return Gdk.ContentProvider.NewForValue (new GObject.Value (layers.IndexOf (item.UserLayer)));
	}

	private void HandleDragBegin (Gtk.DragSource sender, Gtk.DragSource.DragBeginSignalArgs args)
	{
		// The layer is shown at the mouse pointer.
		sender.SetIcon (Gtk.WidgetPaintable.New (this), 0, 0);
	}

	private bool IsUpperHalf (double y)
		=> y < GetHeight () / 2.0;

	private Gdk.DragAction HandleDropMotion (Gtk.DropTarget sender, Gtk.DropTarget.MotionSignalArgs args)
	{
		ShowDropPosition (IsUpperHalf (args.Y));
		return Gdk.DragAction.Move;
	}

	/// <summary>
	/// Shows a line at the new position of the layer.
	/// </summary>
	private void ShowDropPosition (bool? isAbove)
	{
		RemoveCssClass (DROP_ABOVE_CLASS);
		RemoveCssClass (DROP_BELOW_CLASS);

		if (isAbove.HasValue)
			AddCssClass (isAbove.Value ? DROP_ABOVE_CLASS : DROP_BELOW_CLASS);
	}

	private bool HandleDrop (Gtk.DropTarget sender, Gtk.DropTarget.DropSignalArgs args)
	{
		ShowDropPosition (null);

		if (item?.UserLayer is null || !PintaCore.Workspace.HasOpenDocuments)
			return false;

		DocumentLayers layers = PintaCore.Workspace.ActiveDocument.Layers;
		int oldIndex = args.Value.GetInt ();
		int targetIndex = layers.IndexOf (item.UserLayer);

		if (oldIndex < 0 || oldIndex >= layers.Count () || targetIndex < 0)
			return false;

		int newIndex = GetNewIndex (oldIndex, targetIndex, IsUpperHalf (args.Y));

		// The list must not be changed before the end of the drag operation, because this deletes its widgets.
		GLib.Functions.IdleAdd (GLib.Constants.PRIORITY_DEFAULT, () => {
			PintaCore.Actions.Layers.MoveLayer (oldIndex, newIndex);
			return false;
		});

		return true;
	}

	/// <param name="oldIndex">The index of the layer that is dragged.</param>
	/// <param name="targetIndex">The index of the layer at the mouse pointer.</param>
	/// <param name="isAbove">Whether the layer is placed above or below the other one.</param>
	/// <returns>The index after the movement, which takes into account that the layer leaves its old position.</returns>
	public static int GetNewIndex (int oldIndex, int targetIndex, bool isAbove)
	{
		if (oldIndex == targetIndex)
			return oldIndex;

		int index = isAbove ? targetIndex + 1 : targetIndex;
		return oldIndex < index ? index - 1 : index;
	}

	#endregion

	private void MenuGesture_OnPressed (
		Gtk.GestureClick _,
		Gtk.GestureClick.PressedSignalArgs args)
	{
		if (item is null || item.UserLayer is null || !PintaCore.Workspace.HasOpenDocuments)
			return;

		Document doc = PintaCore.Workspace.ActiveDocument;
		// Ensure this is the current layer before opening the menu, since the menu actions
		// apply to the current layer.
		if (doc.Layers.CurrentUserLayer != item.UserLayer)
			doc.Layers.SetCurrentUserLayer (item.UserLayer);

		LayerActions actions = PintaCore.Actions.Layers;

		Gio.Menu operationsSection = Gio.Menu.New ();
		operationsSection.AppendItem (actions.DeleteLayer.CreateMenuItem ());
		operationsSection.AppendItem (actions.DuplicateLayer.CreateMenuItem ());
		operationsSection.AppendItem (actions.MergeLayerDown.CreateMenuItem ());
		operationsSection.AppendItem (actions.ToggleVisibility.CreateMenuItem ());

		Gio.Menu moveSection = Gio.Menu.New ();
		moveSection.AppendItem (actions.MoveLayerToTop.CreateMenuItem ());
		moveSection.AppendItem (actions.MoveLayerUp.CreateMenuItem ());
		moveSection.AppendItem (actions.MoveLayerDown.CreateMenuItem ());
		moveSection.AppendItem (actions.MoveLayerToBottom.CreateMenuItem ());

		Gio.Menu flipSection = Gio.Menu.New ();
		flipSection.AppendItem (actions.FlipHorizontal.CreateMenuItem ());
		flipSection.AppendItem (actions.FlipVertical.CreateMenuItem ());
		flipSection.AppendItem (actions.Rotate180.CreateMenuItem ());
		flipSection.AppendItem (actions.RotateZoom.CreateMenuItem ());

		Gio.Menu propertiesSection = Gio.Menu.New ();
		propertiesSection.AppendItem (actions.Properties.CreateMenuItem ());

		Gio.Menu menu = Gio.Menu.New ();
		menu.AppendSection (null, operationsSection);
		menu.AppendSection (null, moveSection);
		menu.AppendSection (null, flipSection);
		menu.AppendSection (null, propertiesSection);

		Gtk.PopoverMenu popover = Gtk.PopoverMenu.NewFromModel (menu);
		MenuIcons.Enable (popover);
		popover.SetParent (this);
		popover.Popup ();
	}

	/// <summary>
	/// Bind the widget to a different LayersListViewItem.
	/// </summary>
	public void SetItem (LayersListViewItem newItem)
	{
		if (item != null)
			item.LayerModified -= OnLayerModified;

		item = newItem;
		item.LayerModified += OnLayerModified;
		UpdateFromLayer ();
	}

	/// <summary>
	/// Event handler for modifications to the item's layer.
	/// </summary>
	private void OnLayerModified (object? sender, EventArgs e)
	{
		UpdateFromLayer ();
	}

	/// <summary>
	/// Update the widget to reflect the current state of the item's layer.
	/// </summary>
	private void UpdateFromLayer ()
	{
		if (item is null)
			throw new InvalidOperationException ($"{nameof (item)} is null");

		item_label.SetText (item.Label);
		visible_button.SetActive (item.Visible);

		thumbnail_surface = null;
		item_thumbnail.QueueDraw ();
	}

	private void DrawThumbnail (
		Context g,
		int width,
		int height)
	{
		if (item is null)
			throw new InvalidOperationException ($"{nameof (item)} is null");

		thumbnail_surface ??= item.BuildThumbnail (width, height);

		double scale;
		int draw_width;
		int draw_height;

		// The image is more constrained by height than width
		if (width / (double) thumbnail_surface.Width >= height / (double) thumbnail_surface.Height) {
			scale = height / (double) (thumbnail_surface.Height);
			draw_width = thumbnail_surface.Width * height / thumbnail_surface.Height;
			draw_height = height;
		} else {
			scale = width / (double) (thumbnail_surface.Width);
			draw_width = width;
			draw_height = thumbnail_surface.Height * width / thumbnail_surface.Width;
		}

		PointI offset = new (
			X: (int) ((width - draw_width) / 2f),
			Y: (int) ((height - draw_height) / 2f)
		);

		g.Save ();

		g.Rectangle (offset.X, offset.Y, draw_width, draw_height);
		g.Clip ();

		g.SetSource (GetTransparentPattern ());
		g.Paint ();

		g.Scale (scale, scale);
		g.SetSourceSurface (thumbnail_surface, (int) (offset.X / scale), (int) (offset.Y / scale));
		g.Paint ();

		g.Restore ();

		// TODO: scale this box correctly to match layer aspect ratio
		g.SetSourceColor (new Color (0.5, 0.5, 0.5));
		g.Rectangle (offset.X + 0.5, offset.Y + 0.5, draw_width, draw_height);
		g.LineWidth = 1;

		g.Stroke ();

		g.Dispose ();
	}
}
