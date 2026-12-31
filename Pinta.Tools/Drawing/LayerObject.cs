using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// Everything that determines the appearance of a text or a shape, which has its own layer.
/// </summary>
internal interface ILayerObject
{
	/// <summary>
	/// The name of the layer, as long as the user doesn't choose a different one.
	/// </summary>
	string LayerName { get; }

	/// <summary>
	/// The blend mode for the layer, or null if there is no special mode.
	/// </summary>
	BlendMode? BlendMode { get; }

	/// <summary>
	/// The selection that limits the visible area, or null if nothing was selected.
	/// </summary>
	DocumentSelection? Clip { get; }

	LayerObjectImage CreateImage ();
}

/// <summary>
/// An object that can also be edited after the image has been saved.
/// </summary>
internal interface ILayerObject<TSelf> : ILayerObject where TSelf : class, ILayerObject<TSelf>
{
	/// <summary>
	/// Identifies the type in image files. See <see cref="LayerContent.Kind"/>.
	/// </summary>
	static abstract string Kind { get; }

	/// <summary>
	/// Whether an object from an image file has the same limits as an object that is created with the tool.
	/// </summary>
	bool IsValid ();

	/// <summary>
	/// Creates a copy with the current position and blend mode of the layer.
	/// </summary>
	/// <param name="offset">How far the layer has been moved since the object was created.</param>
	TSelf Place (PointI offset, BlendMode blendMode);

	/// <summary>
	/// Creates a copy that covers the same pixels, but without transparent colors.
	/// </summary>
	TSelf MakeOpaque ();
}

/// <param name="Area">The area that contains all visible pixels.</param>
/// <param name="Draw">Draws the object. The context has to use the coordinates of the image.</param>
internal readonly record struct LayerObjectImage (RectangleI Area, Action<Context> Draw);

/// <summary>
/// A tool with an object that can be changed until it is finished.
/// </summary>
internal interface ILayerObjectTool<TObject> where TObject : class, ILayerObject<TObject>
{
	/// <summary>
	/// Begins to edit an object that already has a layer.
	/// </summary>
	void Edit (LayerObjectEditor<TObject> editor);

	/// <summary>
	/// Ends the editing without a change of the image.
	/// </summary>
	void FinishEditing ();
}

/// <summary>
/// Shows a text or a shape while it is edited. If the object has its own layer, the layer only exists while there is an object.
/// </summary>
internal sealed class LayerObjectEditor<TObject> where TObject : class, ILayerObject<TObject>
{
	private readonly ILayerObjectTool<TObject> tool;
	private readonly string icon;

	private int layer_index;

	/// <summary>
	/// Whether the layer belongs to the image.
	/// </summary>
	private bool has_layer;

	/// <summary>
	/// Draws the object if it doesn't have its own layer. This is null if the layer only belongs to the object.
	/// </summary>
	private SharedLayer? shared_layer;

	/// <summary>
	/// Whether the layer was created for the object, so that it is removed together with the object.
	/// </summary>
	private bool is_layer_created = true;

	/// <summary>
	/// The area of the layer that contains the object.
	/// </summary>
	private RectangleI drawn_area = RectangleI.Zero;

	/// <summary>
	/// The state after the last history item.
	/// </summary>
	private TObject? recorded;
	private LayerObjectHistoryItem<TObject>? last_history_item;

	/// <summary>
	/// The layer that was removed together with its object after the last history item.
	/// </summary>
	private UserLayer? removed_layer;

	/// <summary>
	/// The appearance before the first change, if the object was not created with this editor.
	/// </summary>
	private OriginalPixels? original;

	/// <summary>
	/// The object could look different if it is drawn again, for example if a font is missing on this computer, or if a part
	/// of it has been cut off. As long as the object isn't changed, its pixels must stay the same, also after an undo.
	/// </summary>
	private sealed class OriginalPixels
	{
		private readonly TObject layer_object;
		private readonly RectangleI area;
		private readonly ImageSurface pixels;

		public OriginalPixels (PlacedLayerObject<TObject> placed)
		{
			layer_object = placed.Object;
			area = placed.VisibleArea;
			pixels = CairoExtensions.CreateImageSurface (Format.Argb32, area.Width, area.Height);

			using Context g = new (pixels);
			g.SetSourceSurface (placed.Layer.Surface, -area.X, -area.Y);
			g.Paint ();
		}

		public bool IsFor (TObject other)
			=> layer_object.Equals (other);

		public LayerObjectImage CreateImage ()
			=> new (area, g => {
				g.SetSourceSurface (pixels, area.X, area.Y);
				g.Paint ();
			});
	}

	private LayerObjectEditor (ILayerObjectTool<TObject> tool, string icon, Document document, int layerIndex)
	{
		this.tool = tool;
		this.icon = icon;
		Document = document;
		layer_index = layerIndex;
	}

	/// <summary>
	/// Prepares a new object.
	/// </summary>
	/// <param name="createLayer">
	/// Whether the object gets a new layer above the current one. Otherwise, it is drawn on the current layer.
	/// </param>
	public LayerObjectEditor (ILayerObjectTool<TObject> tool, string icon, Document document, bool createLayer)
		: this (tool, icon, document, document.Layers.CurrentUserLayerIndex + (createLayer ? 1 : 0))
	{
		if (createLayer)
			return;

		has_layer = true;
		is_layer_created = false;
		shared_layer = new SharedLayer (document.Layers.CurrentUserLayer.Surface);
	}

	/// <summary>
	/// Edits an object that already has a layer.
	/// </summary>
	public LayerObjectEditor (ILayerObjectTool<TObject> tool, string icon, Document document, PlacedLayerObject<TObject> placed)
		: this (tool, icon, document, placed.LayerIndex)
	{
		has_layer = true;

		// If the object was drawn on an empty layer of the user, it is not the reason for this layer.
		is_layer_created = placed.Layer.Name == placed.Object.LayerName;

		Object = placed.Object;
		recorded = placed.Object;
		drawn_area = placed.VisibleArea;
		original = new OriginalPixels (placed);
	}

	public Document Document { get; }

	/// <summary>
	/// The object that is shown in the layer, or null if there is none.
	/// </summary>
	public TObject? Object { get; private set; }

	/// <summary>
	/// Whether the selected layer is just being changed for the object. This is not a reason to finish the object.
	/// </summary>
	public bool IsChangingLayers { get; private set; }

	/// <summary>
	/// Shows a changed object in the layer.
	/// </summary>
	/// <param name="layerObject">The object, or null to remove it.</param>
	public void Update (TObject? layerObject)
	{
		IsChangingLayers = true;

		try {
			if (layerObject is not null) {
				if (!has_layer)
					AddLayer ();
				Draw (layerObject);
			} else if (has_layer) {
				RemoveObject ();
			}
		} finally {
			IsChangingLayers = false;
		}

		Object = layerObject;
	}

	/// <summary>
	/// Adds a history item for all changes since the last call.
	/// </summary>
	/// <param name="mergeKey">Successive changes with the same key are combined to one history item.</param>
	public void Record (string text, string? mergeKey)
	{
		if (Equals (Object, recorded))
			return;

		DocumentHistory history = Document.History;

		if (mergeKey is not null && last_history_item?.MergeKey == mergeKey && history.Current == last_history_item) {
			last_history_item.After = Object;
			last_history_item.RemovedLayer = removed_layer;
		} else {
			last_history_item = new LayerObjectHistoryItem<TObject> (icon, text, this, recorded, Object, mergeKey) { RemovedLayer = removed_layer };
			history.PushNewItem (last_history_item);
		}

		recorded = Object;
		removed_layer = null;

		StoreContent ();
	}

	/// <summary>
	/// Stores the object in the layer, so that it can be edited again at any later time.
	/// </summary>
	private void StoreContent ()
	{
		// If the layer has other content, the object can't be separated from it anymore after the editing has ended.
		if (Object is not null && has_layer && shared_layer is null or { IsEmpty: true })
			Document.Layers[layer_index].SetContent (TObject.Kind, LayerObjectFormat.Serialize (Object));
	}

	/// <summary>
	/// The next change gets its own history item, even if it has the same key as the last one.
	/// </summary>
	public void EndMerging ()
	{
		last_history_item = null;
	}

	/// <summary>
	/// Changes the layer from the state at one side of a history item to the state at the other side,
	/// and lets the tool edit the object.
	/// </summary>
	/// <param name="removedLayer">The layer of the object if it doesn't belong to the image.</param>
	internal void Restore (TObject? from, TObject? to, ref UserLayer? removedLayer)
	{
		tool.FinishEditing ();

		LayerObjectEditor<TObject> editor = new (tool, icon, Document, layer_index) {
			Object = from,
			recorded = to,
			has_layer = removedLayer is null,
			shared_layer = shared_layer,
			is_layer_created = is_layer_created,
			removed_layer = removedLayer,
			original = original,
		};

		if (editor.has_layer) {

			if (Document.Layers.CurrentUserLayerIndex != layer_index)
				Document.Layers.SetCurrentUserLayer (layer_index);

			editor.drawn_area = Document.Layers[layer_index].Surface.GetBounds ();
		}

		editor.Update (to);
		editor.StoreContent ();

		removedLayer = editor.removed_layer;
		editor.removed_layer = null;

		if (to is not null)
			tool.Edit (editor);
	}

	private void AddLayer ()
	{
		DocumentLayers layers = Document.Layers;
		UserLayer layer = removed_layer ?? layers.CreateLayer (string.Empty);

		removed_layer = null;
		has_layer = true;
		drawn_area = layer.Surface.GetBounds ();

		layers.Insert (layer, layer_index);
		layers.SetCurrentUserLayer (layer_index);
	}

	private void RemoveObject ()
	{
		DocumentLayers layers = Document.Layers;
		UserLayer layer = layers[layer_index];

		if (shared_layer is not null) {
			shared_layer.Restore (layer.Surface);
			Invalidate (drawn_area);
			drawn_area = RectangleI.Zero;
			return;
		}

		// An image always has a layer.
		if (!is_layer_created || layers.Count () == 1) {
			layer.Clear ();
			drawn_area = RectangleI.Zero;
			Document.Workspace.Invalidate ();
			return;
		}

		// If the layer is needed again, it gets the name of its object.
		if (layer.Name == Object?.LayerName)
			layer.Name = string.Empty;

		removed_layer = layer;
		has_layer = false;

		// The layer below is selected afterwards.
		layers.DeleteLayer (layer_index);
	}

	private void Draw (TObject layerObject)
	{
		UserLayer layer = Document.Layers[layer_index];

		if (shared_layer is not null) {
			RectangleI previous = drawn_area;
			drawn_area = shared_layer.Draw (layer.Surface, layerObject);
			Invalidate (Combine (previous, drawn_area));
			return;
		}

		if (layer.Name.Length == 0 || layer.Name == Object?.LayerName)
			layer.Name = layerObject.LayerName;

		if (layerObject.BlendMode != Object?.BlendMode)
			layer.BlendMode = layerObject.BlendMode ?? BlendMode.Normal;

		bool isOriginal = original is not null && original.IsFor (layerObject);
		LayerObjectImage image = isOriginal ? original!.CreateImage () : layerObject.CreateImage ();
		RectangleI area = Document.ClampToImageSize (image.Area);
		RectangleI changed = Combine (drawn_area, area);

		drawn_area = area;

		if (changed.IsEmpty)
			return;

		using (Context g = new (layer.Surface)) {

			g.Rectangle (changed.ToDouble ());
			g.Clip ();

			g.Operator = Operator.Clear;
			g.Paint ();
			g.Operator = Operator.Over;

			if (!isOriginal)
				layerObject.Clip?.Clip (g);

			image.Draw (g);
		}

		Invalidate (changed);
	}

	private static RectangleI Combine (RectangleI first, RectangleI second)
		=> first.IsEmpty ? second : second.IsEmpty ? first : first.Union (second);

	private void Invalidate (RectangleI area)
	{
		if (!area.IsEmpty)
			Document.Workspace.Invalidate (area);
	}
}

/// <summary>
/// The creation, the change, or the removal of a text or a shape. The object can be edited again after an undo or a redo.
/// </summary>
internal sealed class LayerObjectHistoryItem<TObject> : BaseHistoryItem where TObject : class, ILayerObject<TObject>
{
	private readonly LayerObjectEditor<TObject> editor;
	private readonly TObject? before;

	private UserLayer? removed_layer;

	public LayerObjectHistoryItem (
		string icon,
		string text,
		LayerObjectEditor<TObject> editor,
		TObject? before,
		TObject? after,
		string? mergeKey)
		: base (icon, text)
	{
		this.editor = editor;
		this.before = before;
		After = after;
		MergeKey = mergeKey;
	}

	/// <summary>
	/// Successive changes with the same key are combined to one item, for example while a number is increased.
	/// </summary>
	public string? MergeKey { get; }

	/// <summary>
	/// The object after the change, or null if it has been removed.
	/// </summary>
	public TObject? After { get; set; }

	/// <summary>
	/// The layer, as long as it doesn't belong to the image.
	/// </summary>
	public UserLayer? RemovedLayer { get => removed_layer; set => removed_layer = value; }

	public override void Undo ()
		=> editor.Restore (After, before, ref removed_layer);

	public override void Redo ()
		=> editor.Restore (before, After, ref removed_layer);
}
