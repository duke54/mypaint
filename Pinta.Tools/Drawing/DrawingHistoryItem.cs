using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// A copy of the part of a layer that is covered by a drawing.
/// </summary>
internal sealed class LayerBackground : IDisposable
{
	private readonly ImageSurface pixels;

	public LayerBackground (ImageSurface layer, RectangleI area)
	{
		Area = area;
		pixels = CairoExtensions.CreateImageSurface (Format.Argb32, area.Width, area.Height);

		using Context g = new (pixels);
		g.Operator = Operator.Source;
		g.SetSourceSurface (layer, -area.X, -area.Y);
		g.Paint ();
	}

	public RectangleI Area { get; }

	public void CopyTo (ImageSurface layer)
	{
		using Context g = new (layer);
		g.Rectangle (Area.ToDouble ());
		g.Clip ();
		g.Operator = Operator.Source;
		g.SetSourceSurface (pixels, Area.X, Area.Y);
		g.Paint ();
	}

	public void Dispose ()
		=> pixels.Dispose ();
}

/// <summary>
/// A tool with a drawing that can be changed until it is finished.
/// </summary>
/// <typeparam name="TDrawing">All values that determine the appearance of the drawing.</typeparam>
internal interface IDrawingEditor<TDrawing> where TDrawing : class
{
	/// <summary>
	/// Replaces the drawing on a layer by the state before or after a history item.
	/// </summary>
	/// <param name="background">The content of the layer without the drawing.</param>
	/// <param name="drawing">The drawing that can be edited afterwards, or null if there is no drawing.</param>
	void Restore (int layerIndex, LayerBackground? background, TDrawing? drawing);
}

/// <summary>
/// The creation, the change, or the removal of a drawing. The drawing can be edited again after an undo or a redo.
/// </summary>
internal sealed class DrawingHistoryItem<TDrawing> : BaseHistoryItem where TDrawing : class
{
	private readonly IDrawingEditor<TDrawing> editor;
	private readonly int layer_index;
	private readonly TDrawing? before;

	public DrawingHistoryItem (
		string icon,
		string text,
		IDrawingEditor<TDrawing> editor,
		int layerIndex,
		TDrawing? before,
		TDrawing? after,
		LayerBackground? background,
		string? mergeKey)
		: base (icon, text)
	{
		this.editor = editor;
		layer_index = layerIndex;
		this.before = before;
		After = after;
		Background = background;
		MergeKey = mergeKey;
	}

	/// <summary>
	/// Successive changes with the same key are combined to one item, for example while a number is increased.
	/// </summary>
	public string? MergeKey { get; }

	/// <summary>
	/// The drawing after the change, or null if it has been removed.
	/// </summary>
	public TDrawing? After { get; set; }

	/// <summary>
	/// The content of the layer without the drawing. It includes the place of the drawing before and after the change.
	/// This is null if the drawing is completely outside of the image.
	/// </summary>
	public LayerBackground? Background { get; set; }

	public override void Undo ()
		=> editor.Restore (layer_index, Background, before);

	public override void Redo ()
		=> editor.Restore (layer_index, Background, After);
}
