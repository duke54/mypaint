using System;
using System.Runtime.InteropServices;
using Cairo;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// Draws a text or a shape on a layer with other content, and restores this content as soon as the object changes.
/// </summary>
internal sealed class SharedLayer
{
	/// <summary>
	/// While an object is enlarged with the mouse, the copy of the content doesn't have to be enlarged with each movement.
	/// </summary>
	private const int BACKGROUND_MARGIN = 100;

	/// <summary>
	/// The content without the object, for all places where the object has been so far.
	/// </summary>
	private LayerBackground? background;

	/// <param name="surface">The layer without the object</param>
	public SharedLayer (ImageSurface surface)
	{
		IsEmpty = !MemoryMarshal.Cast<ColorBgra, uint> (surface.GetReadOnlyPixelData ()).ContainsAnyExcept (0u);
	}

	/// <summary>
	/// Whether the layer has no visible pixels except for the object.
	/// </summary>
	public bool IsEmpty { get; }

	/// <summary>
	/// Removes the object from the layer.
	/// </summary>
	public void Restore (ImageSurface surface)
	{
		background?.CopyTo (surface);
	}

	/// <summary>
	/// Draws an object instead of the previous one.
	/// </summary>
	/// <returns>The area that contains the object. It can be empty if the object is outside of the image.</returns>
	public RectangleI Draw<TObject> (ImageSurface surface, TObject layerObject) where TObject : class, ILayerObject<TObject>
	{
		Restore (surface);

		LayerObjectImage image = layerObject.CreateImage ();
		RectangleI area = image.Area.Intersect (surface.GetBounds ());

		if (area.IsEmpty)
			return RectangleI.Zero;

		IncludeInBackground (surface, area);

		using ImageSurface result = LayerDrawing.CreateSurface (area);
		using ImageSurface pixels = CreateImage (image, area);

		using (Context g = LayerDrawing.CreateContext (result, area)) {

			g.SetSourceSurface (surface, 0, 0);
			g.Paint ();

			LayerDrawing.Blend (
				g,
				area,
				layerObject.BlendMode,
				paint: g => {
					g.SetSourceSurface (pixels, area.X, area.Y);
					g.Paint ();
				},
				paintCoverage: g => {
					using ImageSurface coverage = CreateImage (layerObject.MakeOpaque ().CreateImage (), area);
					g.SetSourceSurface (coverage, area.X, area.Y);
					g.Paint ();
				});
		}

		using (Context g = new (surface)) {

			g.Rectangle (area.ToDouble ());
			g.Clip ();
			layerObject.Clip?.Clip (g);

			g.Operator = Operator.Source;
			g.SetSourceSurface (result, area.X, area.Y);
			g.Paint ();
		}

		return area;
	}

	/// <param name="surface">The layer without the object</param>
	private void IncludeInBackground (ImageSurface surface, RectangleI area)
	{
		RectangleI previous = background?.Area ?? area;
		RectangleI required = previous.Union (area);

		if (background is not null && required == previous)
			return;

		background?.Dispose ();
		background = new LayerBackground (
			surface,
			required.Inflated (BACKGROUND_MARGIN, BACKGROUND_MARGIN).Intersect (surface.GetBounds ()));
	}

	private static ImageSurface CreateImage (LayerObjectImage image, RectangleI area)
	{
		ImageSurface result = LayerDrawing.CreateSurface (area);
		using Context g = LayerDrawing.CreateContext (result, area);
		image.Draw (g);
		return result;
	}
}
