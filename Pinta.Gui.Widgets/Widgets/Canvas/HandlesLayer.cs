using System;
using System.Collections.Immutable;
using System.Linq;
using Pinta.Core;

namespace Pinta.Gui.Widgets;

/// <summary>
/// Draws the handles of the current tool above the canvas and the empty area around it. Therefore,
/// the handles of a drawing that is partially outside of the image can still be used.
/// </summary>
public sealed class HandlesLayer : Gtk.Picture
{
	private readonly ToolManager tools;
	private readonly Func<PointI> get_canvas_position;

	private uint queued_update_id = 0;

	/// <param name="getCanvasPosition">Returns the position of the canvas within this widget.</param>
	public HandlesLayer (ToolManager tools, Func<PointI> getCanvasPosition)
	{
		this.tools = tools;
		get_canvas_position = getCanvasPosition;

		// The mouse pointer is handled by the canvas window.
		CanTarget = false;
		CanFocus = false;

		// The content has always been drawn for the current size.
		ContentFit = Gtk.ContentFit.Fill;
		CanShrink = true;
	}

	/// <summary>
	/// Draws the handles again before the next frame. There can be several calls before.
	/// </summary>
	public void QueueUpdate ()
	{
		if (queued_update_id > 0)
			return;

		queued_update_id = GLib.Functions.IdleAdd (GLib.Constants.PRIORITY_DEFAULT, () => {
			queued_update_id = 0;
			Update ();
			return false;
		});
	}

	private void Update ()
	{
		ImmutableArray<IToolHandle> handles = [.. (tools.CurrentTool?.Handles ?? []).Where (h => h.Active)];

		int width = GetWidth ();
		int height = GetHeight ();

		if (handles.IsEmpty || width <= 0 || height <= 0) {
			if (Paintable is not null)
				SetPaintable (null);
			return;
		}

		Graphene.Rect bounds = Graphene.Rect.Alloc ();
		bounds.Init (0, 0, width, height);

		PointI position = get_canvas_position ();
		Graphene.Point offset = Graphene.Point.Alloc ();
		offset.Init (position.X, position.Y);

		Gtk.Snapshot snapshot = Gtk.Snapshot.New ();
		snapshot.PushClip (bounds);
		snapshot.Translate (offset);

		foreach (IToolHandle handle in handles)
			handle.Draw (snapshot);

		snapshot.Pop ();

		Graphene.Size size = Graphene.Size.Alloc ();
		size.Init (width, height);
		SetPaintable (snapshot.ToPaintable (size));
	}

	/// <summary>
	/// Removes a queued update. This is called after the document has been closed.
	/// </summary>
	public void CancelUpdate ()
	{
		if (queued_update_id == 0)
			return;

		GLib.Source.Remove (queued_update_id);
		queued_update_id = 0;
	}
}
