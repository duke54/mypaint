using System;
using Cairo;
using Pinta.Core;

namespace Pinta;

/// <summary>
/// Shows an image, which can be enlarged with the scroll wheel and moved by dragging.
/// </summary>
internal sealed class SaveOptionsPreview : Gtk.DrawingArea
{
	private const double MAXIMUM_ZOOM = 32;
	private const double ZOOM_STEP = 1.25;
	private const int CHECKER_SIZE = 16;

	private readonly Pattern checkers;
	private readonly ImageSurface image;
	private bool has_transparency;

	/// <summary>
	/// null means that the whole image is visible, for all sizes of the widget.
	/// </summary>
	private double? zoom;

	/// <summary>
	/// The point of the image in the center of the widget.
	/// </summary>
	private PointD center;
	private PointD drag_start;
	private PointD pointer;

	public SaveOptionsPreview (Size imageSize, double checkerboardBrightness)
	{
		checkers = CairoExtensions.CreateTransparentBackgroundPattern (CHECKER_SIZE, checkerboardBrightness);
		image = CairoExtensions.CreateImageSurface (Format.Argb32, imageSize.Width, imageSize.Height);
		center = new PointD (imageSize.Width / 2.0, imageSize.Height / 2.0);

		Gtk.EventControllerMotion motion = Gtk.EventControllerMotion.New ();
		motion.OnMotion += (_, args) => pointer = new PointD (args.X, args.Y);

		Gtk.EventControllerScroll scroll = Gtk.EventControllerScroll.New (Gtk.EventControllerScrollFlags.Vertical | Gtk.EventControllerScrollFlags.Discrete);
		scroll.OnScroll += (_, args) => {
			ZoomAt (pointer, Zoom * (args.Dy < 0 ? ZOOM_STEP : 1 / ZOOM_STEP));
			return true;
		};

		Gtk.GestureDrag drag = Gtk.GestureDrag.New ();
		drag.OnDragBegin += (_, _) => {
			drag_start = center;
			this.SetCursorFromName ("grabbing");
		};
		drag.OnDragUpdate += (_, args) => {
			center = Limit (new PointD (drag_start.X - args.OffsetX / Zoom, drag_start.Y - args.OffsetY / Zoom));
			QueueDraw ();
		};
		drag.OnDragEnd += (_, _) => this.SetCursorFromName ("grab");

		// --- Initialization (Gtk.Widget)

		Hexpand = true;
		Vexpand = true;
		WidthRequest = 300;
		HeightRequest = 300;
		AddController (motion);
		AddController (scroll);
		AddController (drag);
		SetCursorFromName ("grab");

		// --- Initialization (Gtk.DrawingArea)

		SetDrawFunc ((_, context, width, height) => Draw (context, width, height));
	}

	/// <param name="pixels">All pixels of the image with premultiplied alpha</param>
	public void Show (ReadOnlySpan<ColorBgra> pixels)
	{
		image.Flush (); // Separates the pixels from copies that are possibly still needed for drawing.
		pixels.CopyTo (image.GetPixelData ());
		image.MarkDirty ();
		has_transparency = HasTransparency (pixels);
		QueueDraw ();
	}

	private static bool HasTransparency (ReadOnlySpan<ColorBgra> pixels)
	{
		foreach (ColorBgra pixel in pixels)
			if (pixel.A != 255)
				return true;

		return false;
	}

	public void DisposeImage ()
	{
		SetDrawFunc (null);
		image.Dispose ();
		checkers.Dispose ();
	}

	/// <summary>
	/// The zoom level with the whole image visible. Small images aren't enlarged.
	/// </summary>
	private double FittingZoom
		=> Math.Min (1, Math.Min (GetWidth () / (double) image.Width, GetHeight () / (double) image.Height));

	private double Zoom
		=> zoom ?? FittingZoom;

	/// <summary>
	/// Changes the zoom level without a movement of the image at the position.
	/// </summary>
	private void ZoomAt (PointD position, double newZoom)
	{
		double oldZoom = Zoom;
		newZoom = Math.Min (newZoom, MAXIMUM_ZOOM);

		if (newZoom <= FittingZoom) {
			zoom = null;
			newZoom = FittingZoom;
		} else {
			zoom = newZoom;
		}

		PointD offset = new (position.X - GetWidth () / 2.0, position.Y - GetHeight () / 2.0);

		center = Limit (new PointD (
			center.X + offset.X / oldZoom - offset.X / newZoom,
			center.Y + offset.Y / oldZoom - offset.Y / newZoom));

		QueueDraw ();
	}

	/// <summary>
	/// Avoids empty areas next to the image, unless the image is smaller than the widget.
	/// </summary>
	private PointD Limit (PointD position)
	{
		return new (
			LimitCoordinate (position.X, image.Width, GetWidth ()),
			LimitCoordinate (position.Y, image.Height, GetHeight ()));

		double LimitCoordinate (double value, int imageLength, int widgetLength)
		{
			double margin = Math.Min (imageLength / 2.0, widgetLength / Zoom / 2);
			return Math.Clamp (value, margin, imageLength - margin);
		}
	}

	private void Draw (Context g, int width, int height)
	{
		double currentZoom = Zoom;
		PointD currentCenter = Limit (center);

		// Whole pixels result in a sharp image without enlargement.
		PointD origin = new (
			Math.Round (width / 2.0 - currentCenter.X * currentZoom),
			Math.Round (height / 2.0 - currentCenter.Y * currentZoom));

		RectangleD area = new (
			origin.X,
			origin.Y,
			Math.Max (1, Math.Round (image.Width * currentZoom)),
			Math.Max (1, Math.Round (image.Height * currentZoom)));

		g.Rectangle (0, 0, width, height);
		g.Clip ();

		if (has_transparency)
			g.FillRectangle (area, checkers, origin);

		g.Rectangle (area);
		g.Clip ();
		g.Translate (origin.X, origin.Y);
		g.Scale (area.Width / image.Width, area.Height / image.Height);
		g.SetSourceSurface (image, currentZoom < 1 ? ResamplingMode.Bilinear : ResamplingMode.NearestNeighbor);
		g.Paint ();
	}
}
