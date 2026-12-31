using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// Combines the drawing of a tool with the original content of the current layer.
///
/// The tool draws the shape of its drawing to <see cref="Coverage"/>. When a part of it has changed,
/// this part of the layer is calculated again from its original content. Therefore, no pixel is
/// changed more than once by the same drawing.
/// </summary>
internal sealed class LayerDrawing
{
	private readonly Document document;
	private readonly BlendMode? blend_mode;

	/// <param name="original">A copy of the layer before the drawing was started.</param>
	/// <param name="blendMode">The blend mode, or null if the drawing replaces the content of the layer.</param>
	public LayerDrawing (Document document, ImageSurface original, BlendMode? blendMode)
	{
		this.document = document;
		blend_mode = blendMode;
		Original = original;
		Coverage = new ImageSurface (Format.A8, original.Width, original.Height);
	}

	/// <summary>
	/// The content of the layer before the drawing was started.
	/// </summary>
	public ImageSurface Original { get; }

	/// <summary>
	/// The part of each pixel that belongs to the drawing. This surface only has an alpha channel.
	/// </summary>
	public ImageSurface Coverage { get; }

	/// <summary>
	/// If the drawing replaces the content of the layer, only the pixels of this pattern are replaced.
	/// This is null if all pixels are replaced.
	/// </summary>
	public HatchPattern? ReplacedPattern { get; init; }

	/// <summary>
	/// Updates the current layer in the given area, and redraws the canvas.
	/// </summary>
	/// <param name="setSource">Sets the color or the image of the drawing as the source of the context.</param>
	public void UpdateLayer (RectangleI area, Action<Context> setSource)
	{
		PaintLayer (area, g => {
			setSource (g);
			g.MaskSurface (Coverage, 0, 0);
		});
	}

	/// <summary>
	/// Updates the current layer in the given area with a drawing that can have several colors.
	/// </summary>
	/// <param name="paint">
	/// Paints the drawing with a single operation, and without a change of the operator.
	/// If the drawing replaces the content of the layer, <see cref="Coverage"/> has to contain its shape.
	/// </param>
	public void PaintLayer (RectangleI area, Action<Context> paint)
	{
		area = document.ClampToImageSize (area);

		if (area.IsEmpty)
			return;

		using ImageSurface result = CreateSurface (area);

		using (Context g = CreateContext (result, area)) {

			g.SetSourceSurface (Original, 0, 0);
			g.Paint ();

			Blend (g, area, blend_mode, paint, paintCoverage: g => {
				new ToolFill (Color.Black, Color.Transparent, ReplacedPattern).SetAsSource (g);
				g.MaskSurface (Coverage, 0, 0);
			});
		}

		ShowResult (document, Original, result, area, area.Location);
	}

	/// <summary>
	/// Combines a drawing with the content of a surface.
	/// </summary>
	/// <param name="g">The context of the surface, which uses the coordinates of the image.</param>
	/// <param name="blendMode">The blend mode, or null if the drawing replaces the content.</param>
	/// <param name="paint">Paints the drawing with a single operation, and without a change of the operator.</param>
	/// <param name="paintCoverage">
	/// Paints the pixels that belong to the drawing with full opacity. This is only used if the drawing replaces the content.
	/// </param>
	public static void Blend (Context g, RectangleI area, BlendMode? blendMode, Action<Context> paint, Action<Context> paintCoverage)
	{
		switch (blendMode) {
			case BlendMode.Normal:
				paint (g);
				break;

			case null:
				// Remove the covered part of the original content, and add the drawing instead.
				g.Operator = Operator.DestOut;
				paintCoverage (g);
				g.Operator = Operator.Add;
				paint (g);
				break;

			case BlendMode mode:
				using (ImageSurface drawing = CreateSurface (area)) {
					using (Context drawingContext = CreateContext (drawing, area))
						paint (drawingContext);
					g.BlendSurface (drawing, new PointD (area.X, area.Y), mode);
				}
				break;
		}
	}

	/// <summary>
	/// Replaces the selected part of the current layer by the result of a tool, and redraws the canvas.
	/// </summary>
	/// <param name="original">The content of the layer before the tool was used.</param>
	/// <param name="area">The part of the image that is updated. It must be inside of the image.</param>
	/// <param name="resultPosition">The position of the result in the image.</param>
	public static void ShowResult (Document document, ImageSurface original, ImageSurface result, RectangleI area, PointI resultPosition)
	{
		using (Context g = new (document.Layers.CurrentUserLayer.Surface)) {

			g.Rectangle (area.ToDouble ());
			g.Clip ();
			g.Operator = Operator.Source;

			// Pixels at the edge of the selection can be partially selected, so they have to be restored first.
			g.SetSourceSurface (original, 0, 0);
			g.Paint ();

			document.Selection.Clip (g);
			g.SetSourceSurface (result, resultPosition.X, resultPosition.Y);
			g.Paint ();
		}

		document.Workspace.Invalidate (area);
	}

	/// <summary>
	/// Creates a transparent surface for a part of the image.
	/// </summary>
	public static ImageSurface CreateSurface (RectangleI area)
		=> CairoExtensions.CreateImageSurface (Format.Argb32, area.Width, area.Height);

	/// <returns>A context that uses the coordinates of the image.</returns>
	public static Context CreateContext (ImageSurface surface, RectangleI area)
	{
		Context result = new (surface);
		result.Translate (-area.X, -area.Y);
		return result;
	}
}
