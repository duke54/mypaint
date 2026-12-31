//
// CanvasWindow.cs
//
// Author:
//       Jonathan Pobst <monkey@jpobst.com>
//
// Copyright (c) 2015 Jonathan Pobst
//
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in
// all copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
// THE SOFTWARE.

using System;
using Pinta.Core;
using Pinta.Gui.Widgets;

namespace Pinta;

public sealed class CanvasWindow : Gtk.Grid
{
	private readonly Document document;
	private readonly ChromeManager chrome;
	private readonly ToolManager tools;

	private readonly Ruler horizontal_ruler;
	private readonly Ruler vertical_ruler;
	private readonly Gtk.ScrolledWindow scrolled_window;
	private readonly HandlesLayer handles_layer;
	private readonly Gtk.EventControllerMotion motion_controller;
	private readonly Gtk.GestureDrag drag_controller;
	private readonly Gtk.GestureZoom gesture_zoom;

	private readonly PreferencesManager preferences;

	private uint scroll_margin_update_id = 0;
	private uint auto_scroll_timer_id = 0;
	private PointD last_drag_point = PointD.Zero;

	private PointD current_canvas_pos = PointD.Zero;
	private double cumulative_zoom_amount;

	private bool is_zooming;
	private double scale_before_gesture = 1;

	private const uint AUTO_SCROLL_INTERVAL = 30; // Milliseconds
	private const int AUTO_SCROLL_MAX_STEP = 40; // Pixels
	private const int AUTO_SCROLL_EDGE = 4; // Pixels inside of the window that also trigger scrolling

	/// <summary>
	/// An operation that was started by the first finger.
	/// </summary>
	private sealed record TouchOperation (long StartTime, int HistoryPointer)
	{
		public bool HasEnded { get; init; }

		/// <summary>
		/// The second finger was detected before the end of the operation.
		/// </summary>
		public bool IsCanceled { get; init; }
	}

	private TouchOperation? touch_operation;
	private PointD? touch_center;

	/// <summary>
	/// The time in milliseconds between two fingers that belong to the same gesture.
	/// </summary>
	private const int MAXIMUM_TOUCH_DELAY = 500;

	private const double ZOOM_THRESHOLD_SCROLL = 1.25;
	private const double ZOOM_THRESHOLD_PINCH = 0.1;

	public PintaCanvas Canvas { get; }

	/// <summary>
	/// Raised after the zoom, the scroll position or the size of the window has changed.
	/// </summary>
	public event EventHandler? VisibleAreaChanged;

	public CanvasWindow (
		ChromeManager chrome,
		ToolManager tools,
		Document document,
		ICanvasGridService canvasGrid,
		PreferencesManager preferences)
	{
		Gtk.GestureZoom gestureZoom = Gtk.GestureZoom.New ();
		gestureZoom.SetPropagationPhase (Gtk.PropagationPhase.Bubble);
		gestureZoom.OnBegin += HandleGestureZoomBegin;
		gestureZoom.OnUpdate += HandleGestureZoomUpdate;
		gestureZoom.OnScaleChanged += HandleGestureZoomScaleChanged;

		Gtk.EventControllerScroll scrollController = Gtk.EventControllerScroll.New (Gtk.EventControllerScrollFlags.BothAxes); // Both axes must be captured so the zoom gesture can cancel them
		scrollController.OnScroll += HandleScrollEvent;
		scrollController.OnDecelerate += (_, _) => gestureZoom.IsActive (); // Cancel scroll deceleration when zooming

		PintaCanvas canvas = new (
			tools,
			document,
			canvasGrid,
			preferences
		) {
			// For CSS: add a drop shadow outline to the canvas to give it a clear border
			// when the image is close to the background color.
			Name = "canvas",
		};

		Gtk.Viewport viewPort = new ();
		viewPort.AddController (scrollController);
		viewPort.Child = canvas;
		viewPort.AddCssClass ("canvas-area");

		// Use the drag gesture to forward a sequence of mouse press -> move -> release events to the current tool.
		// This is more reliable than using just a click gesture in combination with the move controller (see bug #1456)
		// Note that we attach this to the root canvas widget, not the canvas, so that it can receive drags that start outside the canvas.
		Gtk.GestureDrag dragController = Gtk.GestureDrag.New ();
		dragController.SetButton (0); // Listen for all mouse buttons.
		dragController.OnDragBegin += OnDragBegin;
		dragController.OnDragUpdate += OnDragUpdate;
		dragController.OnDragEnd += OnDragEnd;

		Gtk.ScrolledWindow scrolledWindow = new () {
			Hexpand = true,
			Vexpand = true,
			Child = viewPort,
		};

		HandlesLayer handlesLayer = new (tools, GetCanvasPosition);

		Gtk.Overlay canvasOverlay = Gtk.Overlay.New ();
		canvasOverlay.Child = scrolledWindow;
		canvasOverlay.AddOverlay (handlesLayer);

		DisableTouchScrolling (scrolledWindow);

		Ruler horizontalRuler = new (Gtk.Orientation.Horizontal) {
			Metric = MetricType.Pixels,
			Visible = false,
		};

		Ruler verticalRuler = new (Gtk.Orientation.Vertical) {
			Metric = MetricType.Pixels,
			Visible = false,
		};

		Gtk.EventControllerMotion motionController = Gtk.EventControllerMotion.New ();
		motionController.OnMotion += HandleMotion;

		// --- Initialization (Gtk.Widget)

		// The mouse handler in PintaCanvas grabs focus away from toolbar widgets, along
		// with DocumentWorkpace.GrabFocusToCanvas()
		Focusable = true;

		AddController (gestureZoom);
		AddController (dragController);
		AddController (motionController);

		// --- Initialization (Gtk.Grid)

		ColumnHomogeneous = false;
		RowHomogeneous = false;

		Attach (horizontalRuler, 1, 0, 1, 1);
		Attach (verticalRuler, 0, 1, 1, 1);
		Attach (canvasOverlay, 1, 1, 1, 1);

		// --- References to keep

		Canvas = canvas;

		this.chrome = chrome;
		this.tools = tools;
		this.document = document;
		this.preferences = preferences;

		scrolled_window = scrolledWindow;
		handles_layer = handlesLayer;
		gesture_zoom = gestureZoom;
		horizontal_ruler = horizontalRuler;
		vertical_ruler = verticalRuler;
		motion_controller = motionController;
		drag_controller = dragController;

		// --- Further initialization

		// Update the margin for overscrolling if the size of the image or the window changes.
		// This needs to be done before the ruler is updated.
		document.Workspace.ViewSizeChanged += UpdateScrollMargin;
		scrolledWindow.Hadjustment!.OnChanged += QueueScrollMarginUpdate;
		scrolledWindow.Vadjustment!.OnChanged += QueueScrollMarginUpdate;
		preferences.Changed += OnPreferencesChanged;

		// Update the ruler when the horizontal or vertical size has changed.
		// This can happen either from the canvas size changing (e.g. zooming),
		// or when the window is resized and the scroll area's size changes.
		scrolledWindow.Hadjustment!.OnChanged += UpdateRulerRange;
		scrolledWindow.Vadjustment!.OnChanged += UpdateRulerRange;

		// Update the ruler when scrolling around.
		scrolledWindow.Hadjustment!.OnValueChanged += UpdateRulerRange;
		scrolledWindow.Vadjustment!.OnValueChanged += UpdateRulerRange;

		// Also update if the view size changed without affecting the size of
		// the canvas widget (e.g. when zoomed out and no scrollbars are required)
		document.Workspace.ViewSizeChanged += UpdateRulerRange;
		document.SelectionChanged += UpdateRulerSelection;

		canvas.HandlesInvalidated += (_, _) => handlesLayer.QueueUpdate ();
		VisibleAreaChanged += (_, _) => {
			handlesLayer.QueueUpdate ();
			canvas.SetVisibleArea (GetVisibleCanvasArea ());
		};

		document.ResolutionChanged += (_, _) => UpdateRulerResolution ();
		UpdateRulerResolution ();
	}

	private void UpdateRulerResolution ()
	{
		horizontal_ruler.Resolution = document.Resolution;
		vertical_ruler.Resolution = document.Resolution;
	}

	private void OnPreferencesChanged (object? sender, EventArgs e)
	{
		UpdateScrollMargin (sender, e);
	}

	/// <summary>
	/// Removes the event handlers that would otherwise keep the widget alive.
	/// This is called after the document has been closed.
	/// </summary>
	public void DisconnectHandlers ()
	{
		preferences.Changed -= OnPreferencesChanged;
		StopAutoScroll ();
		handles_layer.CancelUpdate ();
		Canvas.DisconnectHandlers ();
	}

	/// <summary>
	/// The size of the window changes while GTK computes the layout, when it is not
	/// allowed to change margins. Therefore, the update is delayed.
	/// </summary>
	private void QueueScrollMarginUpdate (object? sender, EventArgs e)
	{
		if (scroll_margin_update_id > 0 || document.Workspace.ScrollMargin == ComputeScrollMargin ())
			return;

		scroll_margin_update_id = GLib.Functions.IdleAdd (GLib.Constants.PRIORITY_DEFAULT, () => {
			scroll_margin_update_id = 0;
			UpdateScrollMargin (this, EventArgs.Empty);
			return false;
		});
	}

	/// <summary>
	/// With overscrolling, half of the window can be empty at each edge of the image,
	/// so that every point of the image can be moved to the center of the window.
	/// </summary>
	private PointI ComputeScrollMargin ()
	{
		if (!preferences.Overscroll)
			return PointI.Zero;

		Size viewSize = document.Workspace.ViewSize;
		double pageWidth = scrolled_window.Hadjustment!.PageSize;
		double pageHeight = scrolled_window.Vadjustment!.PageSize;

		return new (
			viewSize.Width > pageWidth ? (int) (pageWidth / 2) : 0,
			viewSize.Height > pageHeight ? (int) (pageHeight / 2) : 0);
	}

	private void UpdateScrollMargin (object? sender, EventArgs e)
	{
		DocumentWorkspace workspace = document.Workspace;

		PointI previous = workspace.ScrollMargin;
		PointI margin = ComputeScrollMargin ();

		if (previous == margin)
			return;

		workspace.ScrollMargin = margin;
		Canvas.MarginStart = Canvas.MarginEnd = margin.X;
		Canvas.MarginTop = Canvas.MarginBottom = margin.Y;

		// Keep the same part of the image visible.
		MoveAdjustment (scrolled_window.Hadjustment!, workspace.ViewSize.Width, margin.X, margin.X - previous.X);
		MoveAdjustment (scrolled_window.Vadjustment!, workspace.ViewSize.Height, margin.Y, margin.Y - previous.Y);
	}

	private static void MoveAdjustment (Gtk.Adjustment adjustment, int viewLength, int margin, int delta)
	{
		if (delta == 0)
			return;

		double value = adjustment.Value + delta;
		adjustment.Upper = Math.Max (viewLength + 2 * margin, adjustment.PageSize);
		adjustment.Value = value;
	}

	private void UpdateRulerSelection (object? sender, EventArgs e)
	{
		if (document.Selection.Visible) {
			RectangleD bounds = document.Selection.GetBounds ();
			var horizontalBounds = NumberRange.Create (bounds.Left, bounds.Left + bounds.Width);
			var verticalBounds = NumberRange.Create (bounds.Top, bounds.Top + bounds.Height);
			horizontal_ruler.SelectionBounds = horizontalBounds;
			vertical_ruler.SelectionBounds = verticalBounds;
		} else {
			// If there's no selection, clear the highlight
			horizontal_ruler.SelectionBounds = null;
			vertical_ruler.SelectionBounds = null;
		}
	}

	private void HandleMotion (
		Gtk.EventControllerMotion controller,
		Gtk.EventControllerMotion.MotionSignalArgs args)
	{
		PointD rootPoint = new (args.X, args.Y);

		// These coordinates are relative to our grid widget, so transform into the child image
		// view's coordinates, and then to the canvas coordinates.
		this.TranslateCoordinates (Canvas, rootPoint, out PointD viewPos);

		current_canvas_pos = document.Workspace.ViewPointToCanvas (viewPos);
		horizontal_ruler.Position = current_canvas_pos.X;
		vertical_ruler.Position = current_canvas_pos.Y;

		// Forward mouse move events to the current tool when not dragging.
		if (drag_controller.GetStartPoint (out _, out _))
			return;

		if (document.Workspace.PointInCanvas (current_canvas_pos))
			chrome.LastCanvasCursorPoint = current_canvas_pos.ToInt ();

		ToolMouseEventArgs tool_args = new () {
			State = controller.GetCurrentEventState (),
			MouseButton = MouseButton.None,
			PointDouble = current_canvas_pos,
			WindowPoint = viewPos,
			RootPoint = rootPoint,
		};

		tools.DoMouseMove (document, tool_args);
	}

	/// <summary>
	/// By default, a finger would draw only if the whole image is visible, and move the image otherwise.
	/// Here, one finger always uses the current tool, and two fingers move the image.
	/// </summary>
	private static void DisableTouchScrolling (Gtk.ScrolledWindow scrolledWindow)
	{
		Gio.ListModel controllers = scrolledWindow.ObserveControllers ();

		for (uint i = 0; i < controllers.GetNItems (); i++) {
			// The controller for the mouse wheel and the touchpad isn't a gesture.
			if (controllers.GetObject (i) is Gtk.GestureSingle gesture)
				gesture.SetPropagationPhase (Gtk.PropagationPhase.None);
		}
	}

	private static bool IsTouchscreen (Gtk.EventController controller)
		=> controller.GetCurrentEventDevice ()?.GetSource () == Gdk.InputSource.Touchscreen;

	private void HandleGestureZoomBegin (Gtk.Gesture gesture, EventArgs e)
	{
		is_zooming = false;
		scale_before_gesture = document.Workspace.Scale;
		touch_center = null;

		if (!IsTouchscreen (gesture))
			return;

		touch_center = GetTouchCenter ();

		// The first finger has already started to draw.
		if (touch_operation is null)
			return;

		if (touch_operation.HasEnded)
			CancelTouchOperation ();
		else
			touch_operation = touch_operation with { IsCanceled = true };
	}

	private PointD? GetTouchCenter ()
		=> gesture_zoom.GetBoundingBoxCenter (out double x, out double y) ? new PointD (x, y) : null;

	/// <summary>
	/// The image follows the movement of two fingers.
	/// </summary>
	private void HandleGestureZoomUpdate (Gtk.Gesture gesture, EventArgs e)
	{
		if (touch_center is not PointD previous || GetTouchCenter () is not PointD center)
			return;

		// The remaining part of a pixel is used for the next movement.
		PointI delta = new ((int) (previous.X - center.X), (int) (previous.Y - center.Y));

		if (delta != PointI.Zero) {
			document.Workspace.ScrollCanvas (delta);
			touch_center = new PointD (previous.X - delta.X, previous.Y - delta.Y);
		}

		// The zoom also uses the position between the fingers.
		this.TranslateCoordinates (Canvas, center, out PointD viewPoint);
		current_canvas_pos = document.Workspace.ViewPointToCanvas (viewPoint);
	}

	/// <summary>
	/// Removes the part of a drawing that was created before the second finger has touched the screen.
	/// </summary>
	private void CancelTouchOperation ()
	{
		if (touch_operation is not TouchOperation operation)
			return;

		touch_operation = null;

		if (Environment.TickCount64 - operation.StartTime > MAXIMUM_TOUCH_DELAY)
			return;

		if (document.History.Pointer == operation.HistoryPointer + 1)
			document.History.Undo ();
	}

	/// <summary>
	/// The size of the image follows the distance between two fingers on the touchscreen or on the touchpad.
	/// </summary>
	private void HandleGestureZoomScaleChanged (object? sender, EventArgs e)
	{
		double scale = scale_before_gesture * gesture_zoom.GetScaleDelta ();

		// A small movement isn't intended if the fingers only move the image.
		if (!is_zooming && Math.Abs (gesture_zoom.GetScaleDelta () - 1) < ZOOM_THRESHOLD_PINCH)
			return;

		is_zooming = true;
		document.Workspace.ZoomToScale (scale, current_canvas_pos);
	}

	public bool IsMouseOnCanvas
		=> motion_controller.ContainsPointer;

	public bool RulersVisible {
		get => horizontal_ruler.Visible;
		set {
			if (horizontal_ruler.Visible == value) return;
			horizontal_ruler.Visible = value;
			vertical_ruler.Visible = value;
		}
	}

	public MetricType RulerMetric {
		get => horizontal_ruler.Metric;
		set {
			if (horizontal_ruler.Metric == value) return;
			horizontal_ruler.Metric = value;
			vertical_ruler.Metric = value;
		}
	}

	public void UpdateRulerRange (object? sender, EventArgs e)
	{
		PointD lower = PointD.Zero;
		PointD upper = PointD.Zero;

		if (scrolled_window.Hadjustment == null || scrolled_window.Vadjustment == null)
			return;

		DocumentWorkspace workspace = document.Workspace;

		Gtk.Widget viewport = scrolled_window.Child!;
		Size viewSize = workspace.ViewSize;
		PointD offset = new (
			(viewport.GetAllocatedWidth () - viewSize.Width) / 2,
			(viewport.GetAllocatedHeight () - viewSize.Height) / 2);

		if (offset.X > 0) {
			lower = lower with { X = -offset.X / workspace.Scale };
			upper = upper with { X = document.ImageSize.Width - lower.X };
		} else {
			double left = scrolled_window.Hadjustment.Value - workspace.ScrollMargin.X;
			lower = lower with { X = left / workspace.Scale };
			upper = upper with { X = (left + scrolled_window.Hadjustment.PageSize) / workspace.Scale };
		}

		if (offset.Y > 0) {
			lower = lower with { Y = -offset.Y / workspace.Scale };
			upper = upper with { Y = document.ImageSize.Height - lower.Y };
		} else {
			double top = scrolled_window.Vadjustment.Value - workspace.ScrollMargin.Y;
			lower = lower with { Y = top / workspace.Scale };
			upper = upper with { Y = (top + scrolled_window.Vadjustment.PageSize) / workspace.Scale };
		}

		horizontal_ruler.RulerRange = new (lower.X, upper.X);
		vertical_ruler.RulerRange = new (lower.Y, upper.Y);

		VisibleAreaChanged?.Invoke (this, EventArgs.Empty);
	}

	/// <summary>
	/// Computes the visible part of the image in the coordinates of another widget.
	/// </summary>
	public RectangleI GetVisibleImageArea (Gtk.Widget relativeTo)
	{
		Gtk.Widget viewport = scrolled_window.Child!;
		DocumentWorkspace workspace = document.Workspace;

		var (left, width) = GetVisibleRange (scrolled_window.Hadjustment!, viewport.GetWidth (), workspace.ViewSize.Width, workspace.ScrollMargin.X);
		var (top, height) = GetVisibleRange (scrolled_window.Vadjustment!, viewport.GetHeight (), workspace.ViewSize.Height, workspace.ScrollMargin.Y);

		viewport.TranslateCoordinates (relativeTo, new PointD (left, top), out PointD position);

		return new RectangleI (position.ToInt (), new Size (width, height));
	}

	/// <summary>
	/// The position of the upper left corner of the image within the area that can be scrolled.
	/// </summary>
	private PointI GetCanvasPosition ()
	{
		Gtk.Widget viewport = scrolled_window.Child!;
		DocumentWorkspace workspace = document.Workspace;

		return new (
			GetStart (scrolled_window.Hadjustment!, viewport.GetWidth (), workspace.ViewSize.Width, workspace.ScrollMargin.X),
			GetStart (scrolled_window.Vadjustment!, viewport.GetHeight (), workspace.ViewSize.Height, workspace.ScrollMargin.Y));
	}

	/// <summary>
	/// The visible part of the canvas in the coordinates of the canvas.
	/// </summary>
	private RectangleI GetVisibleCanvasArea ()
	{
		Gtk.Widget viewport = scrolled_window.Child!;
		DocumentWorkspace workspace = document.Workspace;

		PointI position = GetCanvasPosition ();
		var (left, width) = GetVisibleRange (scrolled_window.Hadjustment!, viewport.GetWidth (), workspace.ViewSize.Width, workspace.ScrollMargin.X);
		var (top, height) = GetVisibleRange (scrolled_window.Vadjustment!, viewport.GetHeight (), workspace.ViewSize.Height, workspace.ScrollMargin.Y);

		return new RectangleI (left - position.X, top - position.Y, width, height);
	}

	private static int GetStart (Gtk.Adjustment adjustment, int windowLength, int viewLength, int margin)
		=> viewLength < windowLength
		? (windowLength - viewLength) / 2
		: margin - (int) adjustment.Value;

	private static (int Start, int Length) GetVisibleRange (Gtk.Adjustment adjustment, int windowLength, int viewLength, int margin)
	{
		int start = GetStart (adjustment, windowLength, viewLength, margin);

		int visibleStart = Math.Clamp (start, 0, windowLength);
		int visibleEnd = Math.Clamp (start + viewLength, 0, windowLength);

		return (visibleStart, visibleEnd - visibleStart);
	}

	private bool HandleScrollEvent (
		Gtk.EventControllerScroll controller,
		Gtk.EventControllerScroll.ScrollSignalArgs args)
	{
		if (gesture_zoom.IsActive ())
			return true;
		// Allow the user to zoom in/out with Ctrl-Mousewheel or Ctrl-two-finger-scroll
		if (!controller.GetCurrentEventState ().IsControlPressed ())
			return false;

		// "clicky" scroll wheels generate 1 or -1

		if (args.Dy == -1) {
			document.Workspace.ZoomInAroundCanvasPoint (current_canvas_pos);
			return true;
		}

		if (args.Dy == 1) {
			document.Workspace.ZoomOutAroundCanvasPoint (current_canvas_pos);
			return true;
		}

		// analog scroll wheels and scrolling on a touchpad generates a range of values constantly as the user scrolls
		// this might feel "backwards" on a touchpad to some people
		if (args.Dy < 0) {
			if (cumulative_zoom_amount > 0)
				cumulative_zoom_amount = 0;

			cumulative_zoom_amount += args.Dy;
			if (cumulative_zoom_amount <= -ZOOM_THRESHOLD_SCROLL) {
				document.Workspace.ZoomInAroundCanvasPoint (current_canvas_pos);
				cumulative_zoom_amount = 0;
			}

		} else {
			if (cumulative_zoom_amount < 0)
				cumulative_zoom_amount = 0;

			cumulative_zoom_amount += args.Dy;
			if (cumulative_zoom_amount >= ZOOM_THRESHOLD_SCROLL) {
				document.Workspace.ZoomOutAroundCanvasPoint (current_canvas_pos);
				cumulative_zoom_amount = 0;
			}

		}

		return true;
	}

	private void OnDragBegin (Gtk.GestureDrag gesture, Gtk.GestureDrag.DragBeginSignalArgs args)
	{
		// A mouse click on the canvas should grab focus away from any toolbar widgets, etc
		// Using the root canvas widget works best - if the drawing area is given focus, the scroll
		// widget jumps back to the origin.
		GrabFocus ();

		// Note: if we ever regain support for docking multiple canvas
		// widgets side by side (like Pinta 1.7 could), a mouse click should switch
		// the active document to this document.

		// Send the mouse press event to the current tool.
		// Translate coordinates to the canvas widget.
		PointD rootPoint = new (args.StartX, args.StartY);
		this.TranslateCoordinates (Canvas, rootPoint, out PointD viewPoint);
		PointD canvasPoint = document.Workspace.ViewPointToCanvas (viewPoint);

		ToolMouseEventArgs tool_args = new () {
			State = gesture.GetCurrentEventState (),
			PenPressure = PenInput.GetPressure (gesture.GetCurrentEvent ()),
			MouseButton = gesture.GetCurrentMouseButton (),
			PointDouble = canvasPoint,
			WindowPoint = viewPoint,
			RootPoint = rootPoint,
		};

		touch_operation = IsTouchscreen (gesture)
			? new TouchOperation (Environment.TickCount64, document.History.Pointer)
			: null;

		tools.DoMouseDown (document, tool_args);
	}

	private void OnDragUpdate (Gtk.GestureDrag gesture, Gtk.GestureDrag.DragUpdateSignalArgs args)
	{
		gesture.GetStartPoint (out double startX, out double startY);
		PointD rootPoint = new (startX + args.OffsetX, startY + args.OffsetY);

		last_drag_point = rootPoint;
		UpdateAutoScroll ();

		HandleDragMotion (gesture, rootPoint);
	}

	private void HandleDragMotion (Gtk.GestureDrag gesture, PointD rootPoint)
	{
		// Translate coordinates to the canvas widget.
		this.TranslateCoordinates (Canvas, rootPoint, out PointD viewPoint);

		current_canvas_pos = document.Workspace.ViewPointToCanvas (viewPoint);
		if (document.Workspace.PointInCanvas (current_canvas_pos))
			chrome.LastCanvasCursorPoint = current_canvas_pos.ToInt ();

		// Send the mouse move event to the current tool.
		ToolMouseEventArgs tool_args = new () {
			State = gesture.GetCurrentEventState (),
			PenPressure = PenInput.GetPressure (gesture.GetCurrentEvent ()),
			MouseButton = gesture.GetCurrentMouseButton (),
			PointDouble = current_canvas_pos,
			WindowPoint = viewPoint,
			RootPoint = rootPoint,
		};

		tools.DoMouseMove (document, tool_args);
	}

	/// <summary>
	/// Computes how far the canvas should be scrolled in one step, if the
	/// mouse is dragged to the specified point.
	/// </summary>
	private PointI ComputeAutoScrollStep (PointD rootPoint)
	{
		this.TranslateCoordinates (scrolled_window, rootPoint, out PointD point);

		return new (
			ComputeAutoScrollStep (point.X, scrolled_window.GetWidth ()),
			ComputeAutoScrollStep (point.Y, scrolled_window.GetHeight ()));
	}

	/// <summary>
	/// The canvas scrolls faster if the mouse is further away from the edge.
	/// </summary>
	private static int ComputeAutoScrollStep (double position, int length)
	{
		double distance = position switch {
			_ when position < AUTO_SCROLL_EDGE => position - AUTO_SCROLL_EDGE,
			_ when position > length - AUTO_SCROLL_EDGE => position - (length - AUTO_SCROLL_EDGE),
			_ => 0,
		};

		if (distance == 0)
			return 0;

		int step = (int) Math.Clamp (Math.Abs (distance) / 2, 4, AUTO_SCROLL_MAX_STEP);
		return Math.Sign (distance) * step;
	}

	private void UpdateAutoScroll ()
	{
		bool shouldScroll =
			preferences.AutoScroll
			&& tools.AllowAutoScroll
			&& ComputeAutoScrollStep (last_drag_point) != PointI.Zero;

		if (!shouldScroll) {
			StopAutoScroll ();
			return;
		}

		if (auto_scroll_timer_id == 0)
			auto_scroll_timer_id = GLib.Functions.TimeoutAdd (GLib.Constants.PRIORITY_DEFAULT, AUTO_SCROLL_INTERVAL, AutoScrollTick);
	}

	private void StopAutoScroll ()
	{
		if (auto_scroll_timer_id == 0)
			return;

		GLib.Source.Remove (auto_scroll_timer_id);
		auto_scroll_timer_id = 0;
	}

	private bool AutoScrollTick ()
	{
		// The position of the canvas is only updated with the next layout. Therefore, the
		// tool is notified about the previous step before scrolling further.
		HandleDragMotion (drag_controller, last_drag_point);
		document.Workspace.ScrollCanvasWithinImage (ComputeAutoScrollStep (last_drag_point));
		return true;
	}

	private void OnDragEnd (Gtk.GestureDrag gesture, Gtk.GestureDrag.DragEndSignalArgs args)
	{
		StopAutoScroll ();

		gesture.GetStartPoint (out double startX, out double startY);
		PointD rootPoint = new (startX + args.OffsetX, startY + args.OffsetY);

		// Translate coordinates to the canvas widget.
		this.TranslateCoordinates (Canvas, rootPoint, out PointD viewPoint);
		PointD canvasPoint = document.Workspace.ViewPointToCanvas (viewPoint);

		// Send the mouse release event to the current tool.
		ToolMouseEventArgs tool_args = new () {
			State = gesture.GetCurrentEventState (),
			PenPressure = PenInput.GetPressure (gesture.GetCurrentEvent ()),
			MouseButton = gesture.GetCurrentMouseButton (),
			PointDouble = canvasPoint,
			WindowPoint = viewPoint,
			RootPoint = rootPoint,
		};

		tools.DoMouseUp (document, tool_args);

		if (touch_operation is null)
			return;

		if (touch_operation.IsCanceled)
			CancelTouchOperation ();
		else
			touch_operation = touch_operation with { HasEnded = true };
	}

	public bool DoKeyPressEvent (
		Gtk.EventControllerKey controller,
		Gtk.EventControllerKey.KeyPressedSignalArgs args)
	{
		// Give the current tool a chance to handle the key press
		ToolKeyEventArgs tool_args = new () {
			Event = controller.GetCurrentEvent (),
			Key = args.GetKey (),
			State = args.State,
		};

		return tools.DoKeyDown (document, tool_args);
	}

	public bool DoKeyReleaseEvent (
		Gtk.EventControllerKey controller,
		Gtk.EventControllerKey.KeyReleasedSignalArgs args)
	{
		ToolKeyEventArgs tool_args = new () {
			Event = controller.GetCurrentEvent (),
			Key = args.GetKey (),
			State = args.State,
		};

		return tools.DoKeyUp (document, tool_args);
	}
}
