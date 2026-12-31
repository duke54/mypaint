using System;
using System.Collections.Immutable;
using System.Linq;
using Pinta.Core;

namespace Pinta.Tools;

public enum TextHandlePart
{
	/// <summary>
	/// The position doesn't belong to the text.
	/// </summary>
	None,

	/// <summary>
	/// The position is within the text, so a click moves the cursor.
	/// </summary>
	Text,

	/// <summary>
	/// The frame or the icon for moving the text.
	/// </summary>
	Move,
}

/// <summary>
/// Draws the frame around a text that is edited, its cursor, its selection, and an icon for moving it.
/// </summary>
public sealed class TextEditHandle : IToolHandle
{
	/// <summary>
	/// The distance between the text and the frame on the screen.
	/// </summary>
	private const double FRAME_MARGIN = 6;

	/// <summary>
	/// The distance to the frame within which it can be grabbed.
	/// </summary>
	private const double FRAME_GRAB_WIDTH = 5;

	private const double ICON_SIZE = 24;
	private const double ICON_DISTANCE = 4;

	private static readonly Gdk.RGBA dark_color = new () { Red = 0, Green = 0, Blue = 0, Alpha = 0.8f };
	private static readonly Gdk.RGBA light_color = new () { Red = 1, Green = 1, Blue = 1, Alpha = 0.8f };
	private static readonly Gdk.RGBA selection_color = new () { Red = 0.2f, Green = 0.5f, Blue = 0.9f, Alpha = 0.35f };
	private static readonly Gdk.RGBA icon_background = new () { Red = 1, Green = 1, Blue = 1, Alpha = 0.95f };
	private static readonly Gdk.RGBA active_icon_background = new () { Red = 0.2f, Green = 0.5f, Blue = 0.9f, Alpha = 1 };
	private static readonly Gdk.RGBA active_icon_color = new () { Red = 1, Green = 1, Blue = 1, Alpha = 1 };

	private readonly IWorkspaceService workspace;

	public TextEditHandle (IWorkspaceService workspace)
	{
		this.workspace = workspace;
	}

	public bool Active { get; set; }

	/// <summary>
	/// The area of the text on the canvas.
	/// </summary>
	public RectangleI TextArea { get; set; }

	public RectangleI Cursor { get; set; }

	/// <summary>
	/// The cursor is hidden regularly, so that it can be found easily.
	/// </summary>
	public bool IsCursorVisible { get; set; } = true;

	/// <summary>
	/// The selected parts of the text.
	/// </summary>
	public ImmutableArray<RectangleI> Selection { get; set; } = [];

	/// <summary>
	/// Whether the arrow keys move the text. In this case, the icon has a different color.
	/// </summary>
	public bool IsIconActive { get; set; }

	public void Draw (Gtk.Snapshot snapshot)
	{
		foreach (RectangleI part in Selection)
			snapshot.AppendColor (selection_color, ToGrapheneRect (ToView (part)));

		DrawFrame (snapshot);

		if (IsCursorVisible)
			DrawCursor (snapshot);

		DrawIcon (snapshot);
	}

	private void DrawFrame (Gtk.Snapshot snapshot)
	{
		Gsk.PathBuilder builder = Gsk.PathBuilder.New ();
		builder.AddRect (ToGrapheneRect (GetFrame ()));
		Gsk.Path path = builder.ToPath ();

		// The line is visible on dark and on light images.
		snapshot.AppendStroke (path, Gsk.Stroke.New (1), light_color);

		Gsk.Stroke dashed = Gsk.Stroke.New (1);
		dashed.SetDash ([4, 4]);
		snapshot.AppendStroke (path, dashed, dark_color);
	}

	private void DrawCursor (Gtk.Snapshot snapshot)
	{
		RectangleD cursor = ToView (Cursor);
		float x = (float) cursor.X;

		Gsk.PathBuilder builder = Gsk.PathBuilder.New ();
		builder.MoveTo (x, (float) cursor.Y);
		builder.LineTo (x, (float) (cursor.Y + cursor.Height));
		Gsk.Path path = builder.ToPath ();

		snapshot.AppendStroke (path, Gsk.Stroke.New (3), light_color);
		snapshot.AppendStroke (path, Gsk.Stroke.New (1), dark_color);
	}

	/// <summary>
	/// Draws arrows in all four directions.
	/// </summary>
	private void DrawIcon (Gtk.Snapshot snapshot)
	{
		RectangleD area = GetIconArea ();
		float x = (float) (area.X + ICON_SIZE / 2);
		float y = (float) (area.Y + ICON_SIZE / 2);

		Gsk.PathBuilder background = Gsk.PathBuilder.New ();
		background.AddRect (ToGrapheneRect (area));
		Gsk.Path backgroundPath = background.ToPath ();

		snapshot.AppendFill (backgroundPath, Gsk.FillRule.Winding, IsIconActive ? active_icon_background : icon_background);
		snapshot.AppendStroke (backgroundPath, Gsk.Stroke.New (1), dark_color);

		const float END = 8.5f;
		const float HEAD = 3;

		Gsk.PathBuilder lines = Gsk.PathBuilder.New ();
		Gsk.PathBuilder heads = Gsk.PathBuilder.New ();

		foreach ((int dx, int dy) in new[] { (1, 0), (0, 1), (-1, 0), (0, -1) }) {

			lines.MoveTo (x, y);
			lines.LineTo (x + dx * (END - HEAD), y + dy * (END - HEAD));

			heads.MoveTo (x + dx * END, y + dy * END);
			heads.LineTo (x + dx * (END - HEAD) + dy * HEAD, y + dy * (END - HEAD) + dx * HEAD);
			heads.LineTo (x + dx * (END - HEAD) - dy * HEAD, y + dy * (END - HEAD) - dx * HEAD);
			heads.Close ();
		}

		Gdk.RGBA color = IsIconActive ? active_icon_color : dark_color;
		snapshot.AppendStroke (lines.ToPath (), Gsk.Stroke.New (1.5f), color);
		snapshot.AppendFill (heads.ToPath (), Gsk.FillRule.Winding, color);
	}

	/// <summary>
	/// Finds out what happens when the user clicks at the given position.
	/// </summary>
	public TextHandlePart GetPartAt (PointD canvasPosition)
	{
		if (!Active)
			return TextHandlePart.None;

		PointD position = workspace.CanvasPointToView (canvasPosition);

		if (GetIconArea ().ContainsPoint (position))
			return TextHandlePart.Move;

		RectangleD frame = GetFrame ();

		if (!frame.Inflated (FRAME_GRAB_WIDTH, FRAME_GRAB_WIDTH).ContainsPoint (position))
			return TextHandlePart.None;

		return frame.Inflated (-FRAME_GRAB_WIDTH, -FRAME_GRAB_WIDTH).ContainsPoint (position)
			? TextHandlePart.Text
			: TextHandlePart.Move;
	}

	/// <summary>
	/// The area of the window that contains everything.
	/// </summary>
	public RectangleI GetInvalidateRect ()
		=> GetFrame ().ToInt ().Union (GetIconArea ().ToInt ()).Inflated (3, 3);

	private RectangleD GetFrame ()
		=> ToView (TextArea.Union (Cursor)).Inflated (FRAME_MARGIN, FRAME_MARGIN);

	/// <summary>
	/// The icon is next to a corner of the frame. It uses the first corner at which it is completely visible.
	/// </summary>
	private RectangleD GetIconArea ()
	{
		RectangleD frame = GetFrame ();
		RectangleD visible = workspace.ActiveWorkspace.VisibleViewArea;

		double left = frame.X - ICON_DISTANCE - ICON_SIZE;
		double right = frame.X + frame.Width + ICON_DISTANCE;
		double top = frame.Y - ICON_DISTANCE - ICON_SIZE;
		double bottom = frame.Y + frame.Height + ICON_DISTANCE;

		PointD[] positions = [new (right, bottom), new (left, bottom), new (right, top), new (left, top)];

		PointD position = positions
			.Where (p =>
				p.X >= visible.X
				&& p.Y >= visible.Y
				&& p.X + ICON_SIZE <= visible.X + visible.Width
				&& p.Y + ICON_SIZE <= visible.Y + visible.Height)
			.DefaultIfEmpty (new PointD (
				Math.Max (visible.X, Math.Min (right, visible.X + visible.Width - ICON_SIZE - ICON_DISTANCE)),
				Math.Max (visible.Y, Math.Min (bottom, visible.Y + visible.Height - ICON_SIZE - ICON_DISTANCE))))
			.First ();

		return new (position.X, position.Y, ICON_SIZE, ICON_SIZE);
	}

	private RectangleD ToView (RectangleI area)
	{
		PointD start = workspace.CanvasPointToView (new PointD (area.X, area.Y));
		PointD end = workspace.CanvasPointToView (new PointD (area.X + area.Width, area.Y + area.Height));
		return new (start.X, start.Y, end.X - start.X, end.Y - start.Y);
	}

	private static Graphene.Rect ToGrapheneRect (RectangleD area)
	{
		Graphene.Rect result = Graphene.Rect.Alloc ();
		result.Init ((float) area.X, (float) area.Y, (float) area.Width, (float) area.Height);
		return result;
	}
}
