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
}

/// <summary>
/// The part of the box around a shape that is at a certain position.
/// </summary>
/// <param name="Horizontal">Which side is resized. See <see cref="ShapeBox.GetHandlePosition"/>.</param>
/// <param name="Vertical">Which side is resized. See <see cref="ShapeBox.GetHandlePosition"/>.</param>
public readonly record struct ShapeHandlePart (ShapeHandleAction Action, int Horizontal = 0, int Vertical = 0);

/// <summary>
/// Draws the box around a shape with the handles for changing its size and its rotation.
/// </summary>
public sealed class ShapeEditHandle : IToolHandle
{
	/// <summary>
	/// The distance between the box and the handle for the rotation on the screen.
	/// </summary>
	private const double ROTATION_HANDLE_DISTANCE = 26;

	/// <summary>
	/// The handles in the middle of a side are hidden if the side is shorter on the screen.
	/// </summary>
	private const double MINIMUM_SIDE_LENGTH = 32;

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
	private readonly MoveHandle rotation_handle;

	private ShapeBox box;

	/// <summary>
	/// The place of the handle for the rotation. The values are multiplied with half of the height of the box,
	/// and with the distance on the screen.
	/// </summary>
	private (int Side, int Direction) rotation_place = (-1, -1);

	public ShapeEditHandle (IWorkspaceService workspace)
	{
		this.workspace = workspace;

		// If handles overlap, the first one is used.
		(int, int)[] directions = [(1, 1), (-1, -1), (1, -1), (-1, 1), (1, 0), (0, 1), (-1, 0), (0, -1)];

		handles = [.. directions.Select (d => (new MoveHandle (workspace), new ShapeHandlePart (ShapeHandleAction.Resize, d.Item1, d.Item2)))];
		rotation_handle = new MoveHandle (workspace);
	}

	public bool Active { get; set; }

	/// <summary>
	/// The handle for the rotation must not jump to a different place while it is being dragged.
	/// </summary>
	public bool KeepRotationPlace { get; set; }

	public ShapeBox Box {
		get => box;
		set {
			box = value;
			UpdateHandles ();
		}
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

		PointD top = workspace.CanvasPointToView (box.ToCanvas (new (0, rotation_place.Side * Math.Abs (box.Height) / 2)));
		PointD rotation = workspace.CanvasPointToView (rotation_handle.CanvasPosition);

		builder.MoveTo ((float) top.X, (float) top.Y);
		builder.LineTo ((float) rotation.X, (float) rotation.Y);

		Gsk.Path path = builder.ToPath ();

		// The line is visible on dark and on light images.
		snapshot.AppendStroke (path, Gsk.Stroke.New (1), light_line_color);

		Gsk.Stroke dashed = Gsk.Stroke.New (1);
		dashed.SetDash ([4, 4]);
		snapshot.AppendStroke (path, dashed, dark_line_color);

		foreach (MoveHandle handle in GetVisibleHandles ())
			handle.Draw (snapshot);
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

		if (rotation_handle.ContainsPoint (position))
			return new (ShapeHandleAction.Rotate);

		return box.Contains (canvasPosition) ? new (ShapeHandleAction.Move) : default;
	}

	public Gdk.Cursor? GetCursor (ShapeHandlePart part, bool isDragging)
	{
		string? name = part.Action switch {
			ShapeHandleAction.Move => Pinta.Resources.StandardCursors.Move,
			ShapeHandleAction.Rotate => isDragging ? Pinta.Resources.StandardCursors.Grabbing : Pinta.Resources.StandardCursors.Grab,
			ShapeHandleAction.Resize => GetDirectionCursor (part),
			_ => null,
		};

		return name is null ? null : GdkExtensions.CursorFromName (name);
	}

	/// <summary>
	/// The area of the window in which the box is drawn.
	/// </summary>
	public RectangleI GetInvalidateRect ()
	{
		UpdateHandles ();
		return MoveHandle.UnionInvalidateRects (handles.Select (h => h.Handle).Append (rotation_handle));
	}

	private IEnumerable<MoveHandle> GetVisibleHandles ()
		=> handles.Select (h => h.Handle).Where (h => h.Active).Append (rotation_handle);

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

		if (!KeepRotationPlace)
			rotation_place = FindRotationPlace (scale);

		rotation_handle.CanvasPosition = GetRotationPosition (rotation_place, scale);
	}

	/// <summary>
	/// Only the area of the image is visible, so the handle is placed above, below, or inside of the box.
	/// </summary>
	private (int Side, int Direction) FindRotationPlace (double scale)
	{
		(int, int) above = (-1, -1);

		if (!workspace.HasOpenDocuments)
			return above;

		Size size = workspace.ActiveDocument.ImageSize;
		RectangleD image = new (0, 0, size.Width, size.Height);

		(int, int)[] places = [above, (1, 1), (-1, 1)];

		foreach (var place in places)
			if (image.ContainsPoint (GetRotationPosition (place, scale)))
				return place;

		return above;
	}

	private PointD GetRotationPosition ((int Side, int Direction) place, double scale)
		=> box.ToCanvas (new (0, place.Side * Math.Abs (box.Height) / 2 + place.Direction * ROTATION_HANDLE_DISTANCE / scale));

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
