using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Pinta.Core;

namespace Pinta.Tools;

public enum ShapeHandleAction
{
	None,
	Resize,
	Rotate,
	Move,

	/// <summary>
	/// Moves the center of the rotation.
	/// </summary>
	MovePivot,
}

/// <summary>
/// The part of the box around a shape that is at a certain position.
/// </summary>
/// <param name="Horizontal">Which side is resized. See <see cref="ShapeBox.GetHandlePosition"/>.</param>
/// <param name="Vertical">Which side is resized. See <see cref="ShapeBox.GetHandlePosition"/>.</param>
public readonly record struct ShapeHandlePart (ShapeHandleAction Action, int Horizontal = 0, int Vertical = 0);

/// <summary>
/// Draws the box around a shape or a selection with the handles for changing its size, and the center of the rotation.
/// The zone outside of the box is used for the rotation.
/// </summary>
public sealed class ShapeEditHandle : IToolHandle
{
	/// <summary>
	/// The width of the zone for the rotation on the screen.
	/// </summary>
	private const double ROTATION_ZONE_WIDTH = 32;

	/// <summary>
	/// The handles in the middle of a side are hidden if the side is shorter on the screen.
	/// </summary>
	private const double MINIMUM_SIDE_LENGTH = 32;

	/// <summary>
	/// If the box is smaller, the center of the rotation is hidden, because it would be in the way when the box is moved.
	/// </summary>
	private const double MINIMUM_SIZE_FOR_PIVOT = 48;

	private const double PIVOT_RADIUS = 6;
	private const double PIVOT_GRAB_RADIUS = 9;

	private static readonly Gdk.RGBA dark_line_color = new () { Red = 0, Green = 0, Blue = 0, Alpha = 0.8f };
	private static readonly Gdk.RGBA light_line_color = new () { Red = 1, Green = 1, Blue = 1, Alpha = 0.8f };

	/// <summary>
	/// The cursors for a direction, starting at the right, in steps of 45 degrees clockwise.
	/// </summary>
	private static readonly ImmutableArray<string> direction_cursors = [
		Pinta.Resources.StandardCursors.ResizeE,
		Pinta.Resources.StandardCursors.ResizeSE,
		Pinta.Resources.StandardCursors.ResizeS,
		Pinta.Resources.StandardCursors.ResizeSW,
		Pinta.Resources.StandardCursors.ResizeW,
		Pinta.Resources.StandardCursors.ResizeNW,
		Pinta.Resources.StandardCursors.ResizeN,
		Pinta.Resources.StandardCursors.ResizeNE,
	];

	private readonly IWorkspaceService workspace;
	private readonly ImmutableArray<(MoveHandle Handle, ShapeHandlePart Part)> handles;
	private readonly Lazy<Gdk.Cursor> rotation_cursor;

	private ShapeBox box;

	/// <summary>
	/// The place of the center of the rotation before the rotation, as a part of the size of the box.
	/// Therefore, it moves together with the box.
	/// </summary>
	private PointD pivot = PointD.Zero;

	public ShapeEditHandle (IWorkspaceService workspace, IResourceService resources)
	{
		this.workspace = workspace;

		// If handles overlap, the first one is used.
		(int, int)[] directions = [(1, 1), (-1, -1), (1, -1), (-1, 1), (1, 0), (0, 1), (-1, 0), (0, -1)];

		handles = [.. directions.Select (d => (new MoveHandle (workspace), new ShapeHandlePart (ShapeHandleAction.Resize, d.Item1, d.Item2)))];
		rotation_cursor = new (() => Gdk.Cursor.NewFromTexture (resources.GetIcon ("Cursor.Rotate.png"), 12, 12, null));
	}

	public bool Active { get; set; }

	public ShapeBox Box {
		get => box;
		set {
			box = value;
			UpdateHandles ();
		}
	}

	/// <summary>
	/// The center of the rotation on the canvas.
	/// </summary>
	public PointD Pivot {
		get => box.ToCanvas (new (pivot.X * box.Width, pivot.Y * box.Height));
		set {
			PointD local = box.ToLocal (value);
			pivot = new (
				box.Width == 0 ? 0 : local.X / box.Width,
				box.Height == 0 ? 0 : local.Y / box.Height);
		}
	}

	/// <summary>
	/// Moves the center of the rotation back to the center of the box.
	/// </summary>
	public void ResetPivot ()
	{
		pivot = PointD.Zero;
	}

	public void Draw (Gtk.Snapshot snapshot)
	{
		// The zoom factor could have been changed.
		UpdateHandles ();

		Gsk.PathBuilder builder = Gsk.PathBuilder.New ();

		PointD[] corners = [.. GetCorners ().Select (workspace.CanvasPointToView)];

		builder.MoveTo ((float) corners[^1].X, (float) corners[^1].Y);

		foreach (PointD corner in corners)
			builder.LineTo ((float) corner.X, (float) corner.Y);

		Gsk.Path path = builder.ToPath ();

		// The line is visible on dark and on light images.
		snapshot.AppendStroke (path, Gsk.Stroke.New (1), light_line_color);

		Gsk.Stroke dashed = Gsk.Stroke.New (1);
		dashed.SetDash ([4, 4]);
		snapshot.AppendStroke (path, dashed, dark_line_color);

		if (IsPivotVisible ())
			DrawPivot (snapshot);

		foreach (MoveHandle handle in GetVisibleHandles ())
			handle.Draw (snapshot);
	}

	/// <summary>
	/// Draws a circle with a cross.
	/// </summary>
	private void DrawPivot (Gtk.Snapshot snapshot)
	{
		PointD position = workspace.CanvasPointToView (Pivot);

		float x = (float) position.X;
		float y = (float) position.Y;
		const float RADIUS = (float) PIVOT_RADIUS;

		Gsk.PathBuilder builder = Gsk.PathBuilder.New ();
		builder.AddCircle (position.ToGraphenePoint (), RADIUS);
		builder.MoveTo (x - RADIUS, y);
		builder.LineTo (x + RADIUS, y);
		builder.MoveTo (x, y - RADIUS);
		builder.LineTo (x, y + RADIUS);

		Gsk.Path path = builder.ToPath ();
		snapshot.AppendStroke (path, Gsk.Stroke.New (3), light_line_color);
		snapshot.AppendStroke (path, Gsk.Stroke.New (1), dark_line_color);
	}

	/// <summary>
	/// Finds out what happens when the user begins to drag at the given position.
	/// </summary>
	public ShapeHandlePart GetPartAt (PointD canvasPosition)
	{
		if (!Active)
			return default;

		UpdateHandles ();

		PointD position = workspace.CanvasPointToView (canvasPosition);

		foreach (var (handle, part) in handles)
			if (handle.Active && handle.ContainsPoint (position))
				return part;

		if (IsPivotVisible () && workspace.CanvasPointToView (Pivot).Distance (position) <= PIVOT_GRAB_RADIUS)
			return new (ShapeHandleAction.MovePivot);

		if (box.Contains (canvasPosition))
			return new (ShapeHandleAction.Move);

		return GetDistance (canvasPosition) * GetScale () <= ROTATION_ZONE_WIDTH
			? new (ShapeHandleAction.Rotate)
			: default;
	}

	/// <summary>
	/// Computes the distance between a position on the canvas and the box.
	/// </summary>
	private double GetDistance (PointD canvasPosition)
	{
		PointD p = box.ToLocal (canvasPosition);
		double x = Math.Max (0, Math.Abs (p.X) - Math.Abs (box.Width) / 2);
		double y = Math.Max (0, Math.Abs (p.Y) - Math.Abs (box.Height) / 2);
		return Math.Sqrt (x * x + y * y);
	}

	public Gdk.Cursor? GetCursor (ShapeHandlePart part, bool isDragging)
	{
		return part.Action switch {
			ShapeHandleAction.Move => GdkExtensions.CursorFromName (Pinta.Resources.StandardCursors.Move),
			ShapeHandleAction.MovePivot => GdkExtensions.CursorFromName (isDragging ? Pinta.Resources.StandardCursors.Grabbing : Pinta.Resources.StandardCursors.Grab),
			ShapeHandleAction.Resize => GdkExtensions.CursorFromName (GetDirectionCursor (part)),
			ShapeHandleAction.Rotate => rotation_cursor.Value,
			_ => null,
		};
	}

	/// <summary>
	/// The area of the window in which the box is drawn.
	/// </summary>
	public RectangleI GetInvalidateRect ()
	{
		UpdateHandles ();

		RectangleI result = MoveHandle.UnionInvalidateRects (handles.Select (h => h.Handle));

		if (!IsPivotVisible ())
			return result;

		PointD position = workspace.CanvasPointToView (Pivot);
		const double MARGIN = PIVOT_RADIUS + 2;
		return result.Union (new RectangleD (position.X - MARGIN, position.Y - MARGIN, 2 * MARGIN, 2 * MARGIN).ToInt ());
	}

	private IEnumerable<MoveHandle> GetVisibleHandles ()
		=> handles.Select (h => h.Handle).Where (h => h.Active);

	/// <summary>
	/// After the center of the rotation has been moved, it is always visible, because it can't be guessed.
	/// </summary>
	private bool IsPivotVisible ()
	{
		double scale = GetScale ();
		return
			pivot != PointD.Zero
			|| (Math.Abs (box.Width) * scale >= MINIMUM_SIZE_FOR_PIVOT && Math.Abs (box.Height) * scale >= MINIMUM_SIZE_FOR_PIVOT);
	}

	private void UpdateHandles ()
	{
		double scale = GetScale ();
		bool showHorizontal = Math.Abs (box.Width) * scale >= MINIMUM_SIDE_LENGTH;
		bool showVertical = Math.Abs (box.Height) * scale >= MINIMUM_SIDE_LENGTH;

		foreach (var (handle, part) in handles) {
			handle.CanvasPosition = box.GetHandlePosition (part.Horizontal, part.Vertical);
			handle.Active =
				part.Horizontal == 0 ? showHorizontal
				: part.Vertical == 0 ? showVertical
				: true;
		}
	}

	private double GetScale ()
	{
		PointD start = workspace.CanvasPointToView (new PointD (0, 0));
		PointD end = workspace.CanvasPointToView (new PointD (1, 0));
		return Math.Max (1e-6, end.X - start.X);
	}

	private IEnumerable<PointD> GetCorners ()
	{
		yield return box.GetHandlePosition (-1, -1);
		yield return box.GetHandlePosition (1, -1);
		yield return box.GetHandlePosition (1, 1);
		yield return box.GetHandlePosition (-1, 1);
	}

	private string GetDirectionCursor (ShapeHandlePart part)
	{
		double x = box.Width < 0 ? -part.Horizontal : part.Horizontal;
		double y = box.Height < 0 ? -part.Vertical : part.Vertical;
		int step = (int) Math.Round ((Math.Atan2 (y, x) + box.Angle) / (Math.PI / 4));
		return direction_cursors[(step % 8 + 8) % 8];
	}
}
