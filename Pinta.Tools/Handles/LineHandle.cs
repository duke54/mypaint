using System;
using System.Collections.Immutable;
using System.Linq;
using Gtk;
using Pinta.Core;

namespace Pinta.Tools;

public class LineHandle : IToolHandle
{
	private const double ANGLE_STEP = Math.PI / 12;

	private readonly IWorkspaceService workspace;
	private readonly ImmutableArray<MoveHandle> handles;

	private PointD start_position;
	private PointD end_position;
	private MoveHandle? active_handle;
	private MoveHandle? hover_handle;

	public bool Active { get; set; }
	public bool IsDragging => active_handle is not null;

	private MoveHandle StartHandle => handles[0];
	private MoveHandle EndHandle => handles[1];

	public PointD StartPosition => start_position;
	public PointD EndPosition => end_position;

	private readonly Gdk.Cursor grab_cursor = GdkExtensions.CursorFromName (Pinta.Resources.StandardCursors.Grab);

	public LineHandle (IWorkspaceService workspace)
	{
		this.workspace = workspace;
		handles = [new MoveHandle (workspace), new MoveHandle (workspace)];
	}

	public void Draw (Snapshot snapshot)
	{
		foreach (MoveHandle handle in handles) {
			handle.Selected = (handle == hover_handle);
			handle.Draw (snapshot);
		}
	}

	public bool BeginDrag (PointD canvasPos)
	{
		if (!Active)
			return false;

		PointD viewPos = workspace.CanvasPointToView (canvasPos);
		active_handle = handles.FirstOrDefault (c => c.ContainsPoint (viewPos));
		return active_handle is not null;
	}

	public Gdk.Cursor? UpdateHoverHandle (PointD canvasPos, out RectangleI dirty)
	{
		if (!Active) {
			dirty = RectangleI.Zero;
			return null;
		}

		dirty = ComputeInvalidateRect ();
		PointD viewPos = workspace.CanvasPointToView (canvasPos);
		hover_handle = handles.FirstOrDefault (c => c.ContainsPoint (viewPos));
		dirty.Union (ComputeInvalidateRect ());
		return hover_handle is not null ? grab_cursor : null;
	}

	public RectangleI StartNewLine (PointD canvasPos)
	{
		start_position = canvasPos;
		end_position = canvasPos;

		active_handle = EndHandle;
		hover_handle = EndHandle;
		Active = true;

		return UpdateHandles ();
	}

	private RectangleI UpdateHandles ()
	{
		RectangleI dirty = ComputeInvalidateRect ();

		StartHandle.CanvasPosition = start_position;
		EndHandle.CanvasPosition = end_position;

		dirty.Union (ComputeInvalidateRect ());
		return dirty;
	}

	/// <param name="constrainAngle">Whether only certain directions of the line are allowed.</param>
	public RectangleI Drag (PointD canvasPos, bool constrainAngle = false)
	{
		if (active_handle == StartHandle)
			start_position = constrainAngle ? ConstrainAngle (end_position, canvasPos) : canvasPos;
		else
			end_position = constrainAngle ? ConstrainAngle (start_position, canvasPos) : canvasPos;

		return UpdateHandles ();
	}

	/// <summary>
	/// Moves a point to the nearest line through the origin with a multiple of the angle step.
	/// </summary>
	private static PointD ConstrainAngle (PointD origin, PointD point)
	{
		PointD offset = point - origin;
		double angle = Math.Round (Math.Atan2 (offset.Y, offset.X) / ANGLE_STEP) * ANGLE_STEP;
		PointD direction = new (Math.Cos (angle), Math.Sin (angle));

		return origin + direction.Scaled (offset.X * direction.X + offset.Y * direction.Y);
	}

	public void EndDrag ()
	{
		active_handle = null;
	}

	public RectangleI ComputeInvalidateRect ()
		=> MoveHandle.UnionInvalidateRects (handles);

	public RectangleI ApplyData (PointD startPosition, PointD endPosition, bool active)
	{
		this.start_position = startPosition;
		this.end_position = endPosition;
		this.Active = active;
		return UpdateHandles ();
	}
}
