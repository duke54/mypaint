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

/// <param name="Area">The area that contains all visible pixels.</param>
/// <param name="Draw">Draws the object. The context has to use the coordinates of the image.</param>
internal readonly record struct LayerObjectImage (RectangleI Area, Action<Context> Draw);

/// <summary>
/// A tool with an object that can be changed until it is finished.
/// </summary>
internal interface ILayerObjectTool<TObject> where TObject : class, ILayerObject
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
/// Shows a text or a shape in its own layer while it is edited. The layer only exists while there is an object.
/// </summary>
internal sealed class LayerObjectEditor<TObject> where TObject : class, ILayerObject
{
	private readonly ILayerObjectTool<TObject> tool;
	private readonly string icon;

	private int layer_index;

	/// <summary>
	/// Whether the layer belongs to the image.
	/// </summary>
	private bool has_layer;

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
	/// Prepares an object that will get a new layer above the current one.
	/// </summary>
	public LayerObjectEditor (ILayerObjectTool<TObject> tool, string icon, Document document)
	{
		this.tool = tool;
		this.icon = icon;
		Document = document;
		layer_index = document.Layers.CurrentUserLayerIndex + 1;
	}

	/// <summary>
	/// Edits the object of a layer.
	/// </summary>
	public LayerObjectEditor (ILayerObjectTool<TObject> tool, string icon, Document document, int layerIndex, TObject layerObject)
		: this (tool, icon, document)
	{
		layer_index = layerIndex;
		has_layer = true;
		Object = layerObject;
		recorded = layerObject;
		drawn_area = document.Layers[layerIndex].Surface.GetBounds ();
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
	/// <param name="layerObject">The object, or null to remove the layer.</param>
	public void Update (TObject? layerObject)
	{
		IsChangingLayers = true;

		try {
			if (layerObject is not null) {
				if (!has_layer)
					AddLayer ();
				Draw (layerObject);
			} else if (has_layer) {
				RemoveLayer ();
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
		if (Object == recorded)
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

		LayerObjectEditor<TObject> editor = new (tool, icon, Document) {
			Object = from,
			recorded = to,
			layer_index = layer_index,
			has_layer = removedLayer is null,
			removed_layer = removedLayer,
		};

		if (editor.has_layer) {

			if (Document.Layers.CurrentUserLayerIndex != layer_index)
				Document.Layers.SetCurrentUserLayer (layer_index);

			editor.drawn_area = Document.Layers[layer_index].Surface.GetBounds ();
		}

		editor.Update (to);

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

	private void RemoveLayer ()
	{
		DocumentLayers layers = Document.Layers;
		UserLayer layer = layers[layer_index];

		// An image always has a layer.
		if (layers.Count () == 1) {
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

		if (layer.Name.Length == 0 || layer.Name == Object?.LayerName)
			layer.Name = layerObject.LayerName;

		if (layerObject.BlendMode != Object?.BlendMode)
			layer.BlendMode = layerObject.BlendMode ?? BlendMode.Normal;

		LayerObjectImage image = layerObject.CreateImage ();
		RectangleI area = Document.ClampToImageSize (image.Area);
		RectangleI changed = drawn_area.IsEmpty ? area : area.IsEmpty ? drawn_area : drawn_area.Union (area);

		drawn_area = area;

		if (changed.IsEmpty)
			return;

		using (Context g = new (layer.Surface)) {

			g.Rectangle (changed.ToDouble ());
			g.Clip ();

			g.Operator = Operator.Clear;
			g.Paint ();
			g.Operator = Operator.Over;

			layerObject.Clip?.Clip (g);
			image.Draw (g);
		}

		Document.Workspace.Invalidate (changed);
	}
}

/// <summary>
/// The creation, the change, or the removal of a text or a shape. The object can be edited again after an undo or a redo.
/// </summary>
internal sealed class LayerObjectHistoryItem<TObject> : BaseHistoryItem where TObject : class, ILayerObject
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
