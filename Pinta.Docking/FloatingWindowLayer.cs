using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Pinta.Core;
using Pinta.Resources;

namespace Pinta.Docking;

/// <summary>
/// Shows floating windows on top of the workspace. The user can move, resize and close them.
/// </summary>
public sealed class FloatingWindowLayer : Gtk.Overlay
{
	private const int SNAP_DISTANCE = 8;
	private const int RESIZE_BORDER = 5;

	private static readonly Size minimum_size = new (150, 120);

	[Flags]
	private enum Edges
	{
		None = 0,
		Left = 1,
		Right = 2,
		Top = 4,
		Bottom = 8,
	}

	private sealed class WindowState (FloatingWindow window)
	{
		internal FloatingWindow Window { get; } = window;

		/// <summary>
		/// This is null as long as the window is at its default position.
		/// </summary>
		internal WindowPlacement? Placement { get; set; }

		internal RectangleI Bounds { get; set; } = RectangleI.Zero;
		internal bool ContainsPointer { get; set; }
	}

	private readonly PreferencesManager preferences;
	private readonly List<WindowState> windows = [];

	private Size workspace_size = Size.Empty;
	private uint update_id = 0;

	/// <summary>
	/// Computes the visible area of the image, relative to this widget.
	/// Windows that cover the image are translucent, unless they are used.
	/// </summary>
	public Func<RectangleI?>? GetImageArea { get; set; }

	public FloatingWindowLayer (Gtk.Widget workspace, PreferencesManager preferences)
	{
		// The size of other widgets can't be observed. This one always has the same size as the workspace.
		Gtk.DrawingArea sizeObserver = Gtk.DrawingArea.New ();
		sizeObserver.CanTarget = false;
		sizeObserver.OnResize += (_, args) => {
			workspace_size = new Size (args.Width, args.Height);
			QueueUpdate ();
		};

		SetChild (workspace);
		AddOverlay (sizeObserver);

		this.preferences = preferences;
		preferences.Changed += (_, _) => QueueUpdate ();
	}

	public void AddWindow (FloatingWindow window)
	{
		WindowState state = new (window);
		windows.Add (state);

		window.Visible = false;
		AddOverlay (window);

		Gtk.EventControllerMotion pointerController = Gtk.EventControllerMotion.New ();
		pointerController.OnEnter += (_, _) => {
			state.ContainsPointer = true;
			UpdateTranslucency (state);
		};
		pointerController.OnLeave += (_, _) => {
			state.ContainsPointer = false;
			UpdateTranslucency (state);
		};
		window.AddController (pointerController);

		Gtk.GestureClick activationGesture = Gtk.GestureClick.New ();
		activationGesture.SetPropagationPhase (Gtk.PropagationPhase.Capture);
		activationGesture.OnPressed += (_, _) => MoveToFront (window);
		window.AddController (activationGesture);

		AddMoveGesture (state);

		if (window.IsResizable)
			AddResizeGesture (state);
	}

	public void ShowWindow (FloatingWindow window, bool visible)
	{
		if (window.Visible == visible)
			return;

		window.Visible = visible;

		if (visible) {
			MoveToFront (window);
			UpdateLayout ();
		}
	}

	/// <summary>
	/// Moves the window to its original position, and restores the original size.
	/// </summary>
	public void ResetWindow (FloatingWindow window)
	{
		WindowState state = windows.First (s => s.Window == window);
		state.Placement = null;
		UpdateLayout ();
	}

	private void MoveToFront (FloatingWindow window)
	{
		if (GetLastChild () is Gtk.Widget last && last != window)
			window.InsertAfter (this, last);
	}

	#region Settings

	private static string PlacementKey (FloatingWindow window) => $"window-{window.UniqueName}-placement";

	public void LoadSettings (ISettingsService settings)
	{
		foreach (WindowState state in windows)
			state.Placement = WindowPlacement.Parse (settings.GetSetting (PlacementKey (state.Window), string.Empty));

		QueueUpdate ();
	}

	public void SaveSettings (ISettingsService settings)
	{
		foreach (WindowState state in windows)
			settings.PutSetting (PlacementKey (state.Window), state.Placement?.Serialize () ?? string.Empty);
	}

	#endregion

	#region Layout

	/// <summary>
	/// Updates the windows after the size of a window or the visible area of the image has changed.
	/// GTK doesn't allow changes of the margins while it computes the layout. Therefore, the update is delayed.
	/// </summary>
	public void QueueUpdate ()
	{
		if (update_id > 0)
			return;

		update_id = GLib.Functions.IdleAdd (GLib.Constants.PRIORITY_DEFAULT, () => {
			update_id = 0;
			UpdateLayout ();
			return false;
		});
	}

	private void UpdateLayout ()
	{
		if (workspace_size.IsEmpty)
			return;

		foreach (WindowState state in windows.Where (state => state.Window.Visible)) {

			WindowPlacement placement = state.Placement ?? state.Window.DefaultPlacement (workspace_size);

			Size size = state.Window.IsResizable
				? placement.Size
				: state.Window.GetNaturalSize ();

			SetBounds (state, new RectangleI (placement.GetPosition (size, workspace_size), size));
		}
	}

	private void SetBounds (WindowState state, RectangleI bounds)
	{
		FloatingWindow window = state.Window;

		Size minimumSize = window.IsResizable ? minimum_size : bounds.Size;
		RectangleI constrained = WindowPlacement.Constrain (bounds, minimumSize, workspace_size);
		WindowPlacement placement = WindowPlacement.FromBounds (constrained, workspace_size, !window.IsResizable);

		state.Bounds = constrained;

		// The window stays at the same side if the size of the workspace changes before the next update.
		window.Halign = placement.IsRight ? Gtk.Align.End : Gtk.Align.Start;
		window.Valign = placement.IsBottom ? Gtk.Align.End : Gtk.Align.Start;
		window.MarginStart = placement.IsRight ? 0 : placement.OffsetX;
		window.MarginEnd = placement.IsRight ? placement.OffsetX : 0;
		window.MarginTop = placement.IsBottom ? 0 : placement.OffsetY;
		window.MarginBottom = placement.IsBottom ? placement.OffsetY : 0;

		if (window.IsResizable)
			window.SetSizeRequest (constrained.Width, constrained.Height);

		UpdateTranslucency (state);
	}

	private void UpdateTranslucency (WindowState state)
	{
		bool isTranslucent =
			preferences.TranslucentWindows
			&& !state.ContainsPointer
			&& GetImageArea?.Invoke () is RectangleI image
			&& !state.Bounds.Intersect (image).IsEmpty;

		if (isTranslucent)
			state.Window.AddCssClass (Styles.Translucent);
		else
			state.Window.RemoveCssClass (Styles.Translucent);
	}

	#endregion

	#region Mouse

	/// <summary>
	/// Handles a mouse drag on a part of a window. The window moves during the drag,
	/// so all points are converted to the coordinates of the workspace.
	/// </summary>
	private void AddDragGesture (
		Gtk.Widget widget,
		Gtk.PropagationPhase phase,
		Func<PointD, PointI, bool> begin,
		Action<PointI> update)
	{
		PointD start = PointD.Zero;

		PointI ToWorkspace (PointD point)
		{
			widget.TranslateCoordinates (this, point, out PointD result);
			return result.ToInt ();
		}

		Gtk.GestureDrag gesture = Gtk.GestureDrag.New ();
		gesture.SetPropagationPhase (phase);
		gesture.OnDragBegin += (_, args) => {
			start = new PointD (args.StartX, args.StartY);
			gesture.SetState (begin (start, ToWorkspace (start))
				? Gtk.EventSequenceState.Claimed
				: Gtk.EventSequenceState.Denied);
		};
		gesture.OnDragUpdate += (_, args) => update (ToWorkspace (start + new PointD (args.OffsetX, args.OffsetY)));

		widget.AddController (gesture);
	}

	private void AddMoveGesture (WindowState state)
	{
		RectangleI startBounds = RectangleI.Zero;
		PointI startPointer = PointI.Zero;

		AddDragGesture (
			state.Window.TitleArea,
			Gtk.PropagationPhase.Bubble,
			(_, pointer) => {
				startBounds = state.Bounds;
				startPointer = pointer;
				return true;
			},
			pointer => {
				RectangleI moved = new (startBounds.Location + pointer - startPointer, startBounds.Size);

				ImmutableArray<RectangleI> otherWindows = [..
					windows
					.Where (other => other != state && other.Window.Visible)
					.Select (other => other.Bounds)];

				PointI position = WindowPlacement.Snap (moved, otherWindows, workspace_size, SNAP_DISTANCE);
				PlaceWindow (state, new RectangleI (position, startBounds.Size));
			});
	}

	private void AddResizeGesture (WindowState state)
	{
		FloatingWindow window = state.Window;

		Edges edges = Edges.None;
		RectangleI startBounds = RectangleI.Zero;
		PointI startPointer = PointI.Zero;

		Gtk.EventControllerMotion cursorController = Gtk.EventControllerMotion.New ();
		cursorController.SetPropagationPhase (Gtk.PropagationPhase.Capture);
		cursorController.OnMotion += (_, args) => {
			string? cursor = GetCursor (GetEdges (window, new PointD (args.X, args.Y)));
			window.Cursor = cursor is null ? null : Gdk.Cursor.NewFromName (cursor, null);
		};
		window.AddController (cursorController);

		AddDragGesture (
			window,
			Gtk.PropagationPhase.Capture,
			(position, pointer) => {
				edges = GetEdges (window, position);
				startBounds = state.Bounds;
				startPointer = pointer;
				return edges != Edges.None;
			},
			pointer => PlaceWindow (state, Resize (startBounds, edges, pointer - startPointer)));
	}

	private void PlaceWindow (WindowState state, RectangleI bounds)
	{
		SetBounds (state, bounds);
		state.Placement = WindowPlacement.FromBounds (state.Bounds, workspace_size, !state.Window.IsResizable);
	}

	private static RectangleI Resize (RectangleI bounds, Edges edges, PointI distance)
	{
		int left = bounds.X;
		int top = bounds.Y;
		int right = bounds.X + bounds.Width;
		int bottom = bounds.Y + bounds.Height;

		if (edges.HasFlag (Edges.Left))
			left = Math.Clamp (left + distance.X, 0, Math.Max (0, right - minimum_size.Width));
		if (edges.HasFlag (Edges.Right))
			right = Math.Max (right + distance.X, left + minimum_size.Width);
		if (edges.HasFlag (Edges.Top))
			top = Math.Clamp (top + distance.Y, 0, Math.Max (0, bottom - minimum_size.Height));
		if (edges.HasFlag (Edges.Bottom))
			bottom = Math.Max (bottom + distance.Y, top + minimum_size.Height);

		return new (left, top, right - left, bottom - top);
	}

	private static Edges GetEdges (Gtk.Widget window, PointD position)
	{
		Edges result = Edges.None;

		if (position.X < RESIZE_BORDER)
			result |= Edges.Left;
		else if (position.X >= window.GetWidth () - RESIZE_BORDER)
			result |= Edges.Right;

		if (position.Y < RESIZE_BORDER)
			result |= Edges.Top;
		else if (position.Y >= window.GetHeight () - RESIZE_BORDER)
			result |= Edges.Bottom;

		return result;
	}

	private static string? GetCursor (Edges edges) => edges switch {
		Edges.Left => StandardCursors.ResizeW,
		Edges.Right => StandardCursors.ResizeE,
		Edges.Top => StandardCursors.ResizeN,
		Edges.Bottom => StandardCursors.ResizeS,
		Edges.Left | Edges.Top => StandardCursors.ResizeNW,
		Edges.Right | Edges.Top => StandardCursors.ResizeNE,
		Edges.Left | Edges.Bottom => StandardCursors.ResizeSW,
		Edges.Right | Edges.Bottom => StandardCursors.ResizeSE,
		_ => null,
	};

	#endregion
}
