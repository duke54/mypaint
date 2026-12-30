using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Gui.Widgets;

/// <summary>
/// A disc for the selection of the hue (angle) and the saturation (distance from the center).
/// </summary>
internal sealed class ColorWheel : Gtk.DrawingArea
{
	private const int MARGIN = 5;
	private const double MARKER_RADIUS = 4;

	private double hue;
	private double saturation;
	private PointD drag_start;

	/// <summary>
	/// The disc with all colors. It is kept until the size of the widget changes.
	/// </summary>
	private ImageSurface? disc;

	/// <summary>
	/// The user has selected a color. The color can still change until <see cref="EditingFinished"/>.
	/// </summary>
	public event EventHandler? ColorChanged;
	public event EventHandler? EditingFinished;

	public ColorWheel (int size)
	{
		WidthRequest = size;
		HeightRequest = size;

		SetDrawFunc ((_, context, width, height) => Draw (context, width, height));

		Gtk.GestureDrag gesture = Gtk.GestureDrag.New ();

		gesture.OnDragBegin += (_, args) => {
			drag_start = new PointD (args.StartX, args.StartY);
			SelectColorAt (drag_start);
			gesture.SetState (Gtk.EventSequenceState.Claimed);
		};
		gesture.OnDragUpdate += (_, args) => SelectColorAt (drag_start + new PointD (args.OffsetX, args.OffsetY));
		gesture.OnDragEnd += (_, _) => EditingFinished?.Invoke (this, EventArgs.Empty);

		AddController (gesture);
	}

	/// <summary>
	/// 0 to 360
	/// </summary>
	public double Hue => hue;

	/// <summary>
	/// 0 to 1
	/// </summary>
	public double Saturation => saturation;

	public void SetColor (double hue, double saturation)
	{
		if (this.hue == hue && this.saturation == saturation)
			return;

		this.hue = hue;
		this.saturation = saturation;
		QueueDraw ();
	}

	private static double GetRadius (int width, int height)
		=> Math.Max (1, Math.Min (width, height) / 2.0 - MARGIN);

	private void SelectColorAt (PointD position)
	{
		int width = GetWidth ();
		int height = GetHeight ();

		// The y axis points down, but the angle increases counterclockwise.
		double x = position.X - width / 2.0;
		double y = height / 2.0 - position.Y;

		double angle = Math.Atan2 (y, x) * 180 / Math.PI;
		double distance = Math.Sqrt (x * x + y * y) / GetRadius (width, height);

		SetColor (angle < 0 ? angle + 360 : angle, Math.Min (distance, 1));

		ColorChanged?.Invoke (this, EventArgs.Empty);
	}

	private void Draw (Context g, int width, int height)
	{
		double radius = GetRadius (width, height);
		PointD center = new (width / 2.0, height / 2.0);

		int scale = GetScaleFactor ();
		int size = (int) Math.Ceiling (2 * radius * scale);

		if (disc is null || disc.Width != size) {
			disc?.Dispose ();
			disc = CreateDisc (size);
		}

		g.Save ();
		g.Arc (center.X, center.Y, radius, 0, 2 * Math.PI);
		g.Clip ();
		g.Translate (center.X - radius, center.Y - radius);
		g.Scale (2 * radius / size, 2 * radius / size);
		g.SetSourceSurface (disc, 0, 0);
		g.Paint ();
		g.Restore ();

		double angle = hue * Math.PI / 180;

		ColorDrawing.DrawMarker (
			g,
			new PointD (
				center.X + Math.Cos (angle) * saturation * radius,
				center.Y - Math.Sin (angle) * saturation * radius),
			MARKER_RADIUS);
	}

	private static ImageSurface CreateDisc (int size)
	{
		ImageSurface result = CairoExtensions.CreateImageSurface (Format.Argb32, size, size);
		Span<ColorBgra> pixels = result.GetPixelData ();
		double radius = size / 2.0;

		for (int row = 0; row < size; row++) {
			for (int column = 0; column < size; column++) {

				double x = (column + 0.5 - radius) / radius;
				double y = (radius - row - 0.5) / radius;
				double angle = Math.Atan2 (y, x) * 180 / Math.PI;

				HsvColor color = new (
					angle < 0 ? angle + 360 : angle,
					Math.Min (Math.Sqrt (x * x + y * y), 1),
					1);

				pixels[row * size + column] = color.ToBgra ();
			}
		}

		result.MarkDirty ();

		return result;
	}
}
