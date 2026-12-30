using Cairo;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// A copy of the part of a layer that is covered by a shape.
/// </summary>
internal sealed class ShapeBackground
{
	private readonly ImageSurface pixels;

	public ShapeBackground (ImageSurface layer, RectangleI area)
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
}

/// <summary>
/// The creation, the change, or the removal of a shape. The shape can be edited again after an undo or a redo.
/// </summary>
internal sealed class ShapeHistoryItem : BaseHistoryItem
{
	private readonly ShapesTool tool;
	private readonly int layer_index;
	private readonly ShapeDrawing? before;

	public ShapeHistoryItem (
		string icon,
		string text,
		ShapesTool tool,
		int layerIndex,
		ShapeDrawing? before,
		ShapeDrawing? after,
		ShapeBackground? background,
		string? mergeKey)
		: base (icon, text)
	{
		this.tool = tool;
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
	/// The shape after the change, or null if it has been removed.
	/// </summary>
	public ShapeDrawing? After { get; set; }

	/// <summary>
	/// The content of the layer without the shape. It includes the place of the shape before and after the change.
	/// This is null if the shape is completely outside of the image.
	/// </summary>
	public ShapeBackground? Background { get; set; }

	public override void Undo ()
		=> tool.Restore (layer_index, Background, before);

	public override void Redo ()
		=> tool.Restore (layer_index, Background, After);
}
