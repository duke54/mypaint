using System;
using System.Collections.Generic;
using Pinta.Core;

namespace Pinta.Gui.Widgets;

/// <summary>
/// The image that is shown on the canvas.
///
/// GTK has to transfer a texture completely to the graphics card if a part of it has changed, which takes
/// too much time for a large image. Therefore, the texture only contains the visible part of the image,
/// and it has a lower resolution if the user has zoomed out.
/// </summary>
internal sealed class CanvasImage
{
	/// <summary>
	/// The texture is larger than the visible part, so that it doesn't have to be created again
	/// for each step while scrolling. This is the length in the coordinates of the window.
	/// </summary>
	private const int MARGIN = 256;

	private readonly CanvasRenderer renderer;

	/// <summary>
	/// The complete image with its original size.
	/// </summary>
	private Cairo.ImageSurface? surface;

	/// <summary>
	/// The complete image with a lower resolution, or null if it isn't needed.
	/// </summary>
	private Cairo.ImageSurface? reduced_surface;
	private int reduction = 1;

	private Gdk.Texture? texture;

	/// <summary>
	/// The part of the image, or of the image with a lower resolution, that the texture contains.
	/// </summary>
	private RectangleI texture_area = RectangleI.Zero;

	/// <summary>
	/// The part of the image that has changed since the texture was created.
	/// </summary>
	private RectangleI? modified_area;

	public CanvasImage (CanvasRenderer renderer)
	{
		this.renderer = renderer;
	}

	public bool IsEmpty => surface is null;

	/// <summary>
	/// The number of pixels on the screen for one unit of the window.
	/// </summary>
	public int ScreenScale { get; set; } = 1;

	/// <summary>
	/// Combines the layers in the given area.
	/// </summary>
	public void Update (Size size, IReadOnlyList<Layer> layers, RectangleI area)
	{
		if (surface is null || surface.GetSize () != size) {

			surface?.Dispose ();
			surface = CairoExtensions.CreateImageSurface (Cairo.Format.Argb32, size.Width, size.Height);
			area = surface.GetBounds ();

			reduced_surface?.Dispose ();
			reduced_surface = null;
			texture = null;
		}

		// The scale is applied when the texture is drawn.
		renderer.Initialize (size, size);
		renderer.Render (layers, surface, offset: PointI.Zero, clipRect: area);

		if (reduced_surface is not null)
			CairoExtensions.ReduceSurface (surface, reduced_surface, reduction, area);

		modified_area = modified_area?.Union (area) ?? area;
	}

	/// <summary>
	/// Whether the texture has to be created again because other parts of the image are visible.
	/// </summary>
	public bool NeedsUpdate (Size viewSize, RectangleI visibleArea)
	{
		if (surface is null || visibleArea.IsEmpty)
			return false;

		if (texture is null || reduction != GetReduction (surface.GetSize (), viewSize))
			return true;

		RectangleI required = GetTextureArea (viewSize, visibleArea, MARGIN / 2);
		return texture_area.Intersect (required) != required;
	}

	/// <summary>
	/// Draws the visible part of the image.
	/// </summary>
	/// <param name="viewSize">The size of the complete image on the screen.</param>
	/// <param name="visibleArea">The part of this size that is visible in the window.</param>
	public void Draw (Gtk.Snapshot snapshot, Size viewSize, RectangleI visibleArea)
	{
		if (surface is null)
			throw new InvalidOperationException ("Canvas was never invalidated!");

		if (visibleArea.IsEmpty)
			return;

		UpdateReduction (surface, viewSize);
		UpdateTexture (reduced_surface ?? surface, viewSize, visibleArea);

		if (texture is null)
			return;

		double scaleX = viewSize.Width * reduction / (double) surface.Width;
		double scaleY = viewSize.Height * reduction / (double) surface.Height;

		Graphene.Rect bounds = Graphene.Rect.Alloc ();
		bounds.Init (
			(float) (texture_area.X * scaleX),
			(float) (texture_area.Y * scaleY),
			(float) (texture_area.Width * scaleX),
			(float) (texture_area.Height * scaleY));

		// The pixels have to be clearly visible if the image is enlarged.
		Gsk.ScalingFilter filter = scaleX >= 1.0 ? Gsk.ScalingFilter.Nearest : Gsk.ScalingFilter.Linear;

		// The last pixels of a reduced image can be partially outside of the image.
		Graphene.Rect viewBounds = Graphene.Rect.Alloc ();
		viewBounds.Init (0, 0, viewSize.Width, viewSize.Height);

		snapshot.PushClip (viewBounds);
		snapshot.AppendScaledTexture (texture, filter, bounds);
		snapshot.Pop ();
	}

	/// <summary>
	/// The number of pixels in each direction that can be combined without a visible difference.
	/// </summary>
	private int GetReduction (Size imageSize, Size viewSize)
	{
		if (viewSize.Width <= 0 || viewSize.Height <= 0)
			return 1;

		int factor = Math.Min (imageSize.Width / viewSize.Width, imageSize.Height / viewSize.Height) / ScreenScale;
		return Math.Max (1, factor);
	}

	private void UpdateReduction (Cairo.ImageSurface surface, Size viewSize)
	{
		int newReduction = GetReduction (surface.GetSize (), viewSize);

		if (newReduction == reduction && (reduced_surface is not null || newReduction == 1))
			return;

		reduced_surface?.Dispose ();
		reduced_surface = null;
		reduction = newReduction;
		texture = null;

		if (reduction == 1)
			return;

		Size size = CairoExtensions.GetReducedSize (surface.GetSize (), reduction);
		reduced_surface = CairoExtensions.CreateImageSurface (Cairo.Format.Argb32, size.Width, size.Height);
		CairoExtensions.ReduceSurface (surface, reduced_surface, reduction, surface.GetBounds ());
	}

	private void UpdateTexture (Cairo.ImageSurface source, Size viewSize, RectangleI visibleArea)
	{
		RectangleI required = GetTextureArea (viewSize, visibleArea, MARGIN / 2);

		if (texture is null || texture_area.Intersect (required) != required) {
			texture_area = GetTextureArea (viewSize, visibleArea, MARGIN);
			texture = CreateTexture (source, texture_area);
			modified_area = null;
			return;
		}

		if (modified_area is not RectangleI modified)
			return;

		modified_area = null;

		RectangleI changed = RectangleI.FromLTRB (
			modified.Left / reduction,
			modified.Top / reduction,
			modified.Right / reduction,
			modified.Bottom / reduction).Intersect (texture_area);

		if (changed.IsEmpty)
			return;

		RectangleI region = new (changed.X - texture_area.X, changed.Y - texture_area.Y, changed.Width, changed.Height);
		texture = CreateTexture (source, texture_area, texture, region);
	}

	/// <param name="margin">The length in the coordinates of the window.</param>
	/// <returns>The area in the coordinates of the image, or of the reduced image.</returns>
	private RectangleI GetTextureArea (Size viewSize, RectangleI visibleArea, int margin)
	{
		Size size = (reduced_surface ?? surface!).GetSize ();
		double scaleX = viewSize.Width * reduction / (double) surface!.Width;
		double scaleY = viewSize.Height * reduction / (double) surface.Height;

		int left = (int) Math.Floor ((visibleArea.X - margin) / scaleX);
		int top = (int) Math.Floor ((visibleArea.Y - margin) / scaleY);
		int right = (int) Math.Ceiling ((visibleArea.X + visibleArea.Width + margin) / scaleX);
		int bottom = (int) Math.Ceiling ((visibleArea.Y + visibleArea.Height + margin) / scaleY);

		left = Math.Clamp (left, 0, size.Width);
		top = Math.Clamp (top, 0, size.Height);
		right = Math.Clamp (right, left, size.Width);
		bottom = Math.Clamp (bottom, top, size.Height);

		return new (left, top, right - left, bottom - top);
	}

	private static Gdk.Texture? CreateTexture (
		Cairo.ImageSurface source,
		RectangleI area,
		Gdk.Texture? previous = null,
		RectangleI? changedRegion = null)
	{
		if (area.IsEmpty)
			return null;

		Gdk.MemoryTextureBuilder builder = new () {
			// The surface is drawn again after each change. GTK only reads the changed region of the
			// new texture, and doesn't use the previous one anymore.
			Bytes = SharedSurfaceBytes.Create (source, area),
			Stride = (ulong) source.Stride,
			Width = area.Width,
			Height = area.Height,
			Format = Gdk.MemoryFormat.B8g8r8a8Premultiplied,
			UpdateTexture = previous,
			UpdateRegion = CairoExtensions.CreateRegion (changedRegion ?? RectangleI.Zero),
		};

		return builder.Build ();
	}
}
