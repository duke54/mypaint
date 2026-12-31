using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Gui.Widgets;

/// <summary>
/// Shows the image with four corners that can be moved, also to positions outside of the image.
/// </summary>
public sealed class QuadrilateralPicker : Gtk.Box
{
	private const int MAX_IMAGE_SIZE = 240;
	private const int MARGIN = 40;
	private const double HANDLE_RADIUS = 5;

	private static readonly Color line_color = new (0.2, 0.5, 0.9);

	private readonly IWorkspaceService workspace;
	private readonly Gtk.DrawingArea drawing_area;
	private readonly Size image_size;

	private ImageSurface? thumbnail;
	private int? dragged_corner;
	private PointD drag_start;

	public QuadrilateralPicker (IWorkspaceService workspace, Quadrilateral value)
	{
		this.workspace = workspace;
		this.value = value;

		double scale = MAX_IMAGE_SIZE / (double) Math.Max (workspace.ImageSize.Width, workspace.ImageSize.Height);
		image_size = new (
			Math.Max (1, (int) (workspace.ImageSize.Width * scale)),
			Math.Max (1, (int) (workspace.ImageSize.Height * scale)));

		drawing_area = Gtk.DrawingArea.New ();
		drawing_area.SetSizeRequest (image_size.Width + 2 * MARGIN, image_size.Height + 2 * MARGIN);
		drawing_area.SetDrawFunc ((_, g, _, _) => Draw (g));

		Gtk.GestureDrag drag = Gtk.GestureDrag.New ();
		drag.SetButton (GtkExtensions.MOUSE_LEFT_BUTTON);
		drag.OnDragBegin += (_, args) => {
			drag_start = new (args.StartX, args.StartY);
			dragged_corner = FindCorner (drag_start);
			drag.SetState (dragged_corner is null ? Gtk.EventSequenceState.Denied : Gtk.EventSequenceState.Claimed);
		};
		drag.OnDragUpdate += (_, args) => MoveCorner (drag_start + new PointD (args.OffsetX, args.OffsetY));
		drag.OnDragEnd += (_, _) => dragged_corner = null;
		drawing_area.AddController (drag);

		Gtk.Button reset = Gtk.Button.NewWithLabel (Translations.GetString ("Reset"));
		reset.Valign = Gtk.Align.Start;
		reset.OnClicked += (_, _) => Value = Quadrilateral.Full;

		SetOrientation (Gtk.Orientation.Horizontal);
		Spacing = 6;
		Append (drawing_area);
		Append (reset);
	}

	public event EventHandler? ValueChanged;

	private Quadrilateral value;

	public Quadrilateral Value {
		get => value;
		private set {
			if (this.value == value)
				return;

			this.value = value;
			drawing_area.QueueDraw ();
			ValueChanged?.Invoke (this, EventArgs.Empty);
		}
	}

	private PointD ToWidget (PointD position)
		=> new (MARGIN + position.X * image_size.Width, MARGIN + position.Y * image_size.Height);

	private int? FindCorner (PointD point)
	{
		const double MAX_DISTANCE = 20;

		int? result = null;
		double closest = MAX_DISTANCE;

		for (int i = 0; i < Quadrilateral.CORNER_COUNT; i++) {
			double distance = ToWidget (value.GetCorner (i)).Distance (point);
			if (distance > closest)
				continue;
			closest = distance;
			result = i;
		}

		return result;
	}

	private void MoveCorner (PointD point)
	{
		if (dragged_corner is not int corner)
			return;

		double x = Math.Clamp (point.X, 0, image_size.Width + 2 * MARGIN);
		double y = Math.Clamp (point.Y, 0, image_size.Height + 2 * MARGIN);
		Value = Value.WithCorner (corner, new ((x - MARGIN) / image_size.Width, (y - MARGIN) / image_size.Height));
	}

	private void Draw (Context g)
	{
		thumbnail ??= CreateThumbnail ();

		g.SetSourceSurface (thumbnail, MARGIN, MARGIN);
		g.Paint ();

		PointD[] corners = new PointD[Quadrilateral.CORNER_COUNT];
		for (int i = 0; i < corners.Length; i++)
			corners[i] = ToWidget (value.GetCorner (i));

		// The white line is visible on dark images, and the blue one on light images.
		g.NewPath ();
		foreach (PointD corner in corners)
			g.LineTo (corner.X, corner.Y);
		g.ClosePath ();
		g.SetSourceColor (Color.White);
		g.LineWidth = 3;
		g.StrokePreserve ();
		g.SetSourceColor (line_color);
		g.LineWidth = 1.5;
		g.Stroke ();

		foreach (PointD corner in corners) {
			RectangleD handle = new (corner.X - HANDLE_RADIUS, corner.Y - HANDLE_RADIUS, 2 * HANDLE_RADIUS, 2 * HANDLE_RADIUS);
			g.FillEllipse (handle, line_color);
			g.DrawEllipse (handle, Color.White, 2);
		}

		g.Dispose ();
	}

	private ImageSurface CreateThumbnail ()
	{
		ImageSurface result = CairoExtensions.CreateImageSurface (Format.Argb32, image_size.Width, image_size.Height);
		using Context g = new (result);
		g.Scale (image_size.Width / (double) workspace.ImageSize.Width, image_size.Height / (double) workspace.ImageSize.Height);
		workspace.ActiveDocument.Layers.CurrentUserLayer.Draw (g);
		return result;
	}
}
