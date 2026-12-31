// 
// BaseTransformTool.cs
//  
// Author:
//       Volodymyr <${AuthorEmail}>
// 
// Copyright (c) 2012 Volodymyr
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
using System.Collections.Generic;
using Cairo;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// Base class for the tools that move, resize and rotate the selection or its content.
/// </summary>
public abstract class BaseTransformTool : BaseTool
{
	/// <summary>
	/// The smallest size of a box. A smaller size would make it impossible to enlarge the content again.
	/// </summary>
	private const double MINIMUM_SIZE = 1;

	private readonly IWorkspaceService workspace;
	private readonly ShapeEditHandle handle;

	private readonly Matrix transform = CairoExtensions.CreateIdentityMatrix ();

	private bool is_activated;

	/// <summary>
	/// Whether the mouse button is pressed. Nothing is changed before the mouse has been moved.
	/// </summary>
	private bool using_mouse;
	private MouseButton drag_button;
	private BoxDrag box_drag;
	private bool is_copying;

	/// <summary>
	/// Whether the selection is being changed with the mouse or with the keyboard.
	/// </summary>
	private bool is_transforming;

	private ShapeBox current_box;

	/// <summary>
	/// Initializes a new instance of the <see cref="BaseTransformTool"/> class.
	/// </summary>
	public BaseTransformTool (IServiceProvider services) : base (services)
	{
		workspace = services.GetService<IWorkspaceService> ();
		handle = new ShapeEditHandle (workspace, Resources);

		workspace.SelectionChanged += (_, _) => UpdateHandle ();
	}

	public override IEnumerable<IToolHandle> Handles => [handle];

	protected override bool ShowSelectionFlipButtons => true;

	/// <summary>
	/// Whether the whole image is moved if there is no selection.
	/// </summary>
	protected virtual bool UsesImageWithoutSelection => false;

	protected override void OnActivated (Document? document)
	{
		base.OnActivated (document);

		is_activated = true;
		handle.ResetPivot ();
		UpdateHandle ();
	}

	protected override void OnDeactivated (Document? document, BaseTool? newTool)
	{
		base.OnDeactivated (document, newTool);

		is_activated = false;
		handle.Active = false;
	}

	/// <summary>
	/// Shows the handles at the current place of the selection.
	/// </summary>
	private void UpdateHandle ()
	{
		if (!is_activated || is_transforming)
			return;

		Document? document = workspace.HasOpenDocuments ? workspace.ActiveDocument : null;
		RectangleI changedWindowArea = GetWindowArea ();

		if (document is not null && GetBox (document) is ShapeBox box) {

			// The center of the rotation is only kept while the same selection is changed with a move tool.
			if (document.Selection.TransformBox is null && box != handle.Box)
				handle.ResetPivot ();

			handle.Box = box;
			handle.Active = true;

		} else {
			handle.Active = false;
		}

		document?.Workspace.InvalidateWindowRect (changedWindowArea.Union (GetWindowArea ()));
	}

	private RectangleI GetWindowArea ()
		=> handle.Active ? handle.GetInvalidateRect () : RectangleI.Zero;

	private ShapeBox? GetBox (Document document)
	{
		DocumentSelection selection = document.Selection;

		if (selection.Visible && selection.SelectionPolygons.Count > 0)
			return selection.TransformBox ?? ShapeBox.FromRectangle (GetSourceRectangle (document));

		return UsesImageWithoutSelection
			? ShapeBox.FromRectangle (new RectangleD (0, 0, document.ImageSize.Width, document.ImageSize.Height))
			: null;
	}

	protected override void OnMouseDown (
		Document document,
		ToolMouseEventArgs e)
	{
		if (using_mouse || is_transforming || e.MouseButton is not (MouseButton.Left or MouseButton.Right))
			return;

		if (GetBox (document) is not ShapeBox box)
			return;

		ShapeHandlePart part = GetPartAt (e);

		if (part.Action == ShapeHandleAction.None && !document.Workspace.PointInCanvas (e.PointDouble))
			return;

		using_mouse = true;
		is_copying = e.IsControlPressed;
		drag_button = e.MouseButton;
		current_box = box;

		// A small selection is difficult to hit, so it can be moved from anywhere.
		box_drag = new BoxDrag (
			part.Action == ShapeHandleAction.None ? new (ShapeHandleAction.Move) : part,
			box,
			e.PointDouble,
			handle.Pivot);

		UpdateCursor (box_drag.Part);
	}

	/// <summary>
	/// With the right mouse button, the selection is always rotated.
	/// </summary>
	private ShapeHandlePart GetPartAt (ToolMouseEventArgs e)
		=> e.MouseButton == MouseButton.Right
		? new (ShapeHandleAction.Rotate)
		: handle.GetPartAt (e.PointDouble);

	private void UpdateCursor (ShapeHandlePart part)
	{
		Gdk.Cursor? cursor = part.Action == ShapeHandleAction.Move ? null : handle.GetCursor (part, using_mouse);
		SetCursor (cursor ?? DefaultCursor);
	}

	protected override void OnMouseMove (
		Document document,
		ToolMouseEventArgs e)
	{
		if (!using_mouse) {
			if (!is_transforming)
				UpdateCursor (handle.GetPartAt (e.PointDouble));
			return;
		}

		if (box_drag.Part.Action == ShapeHandleAction.MovePivot) {
			RectangleI changedWindowArea = GetWindowArea ();
			handle.Pivot = e.PointDouble;
			document.Workspace.InvalidateWindowRect (changedWindowArea.Union (GetWindowArea ()));
			return;
		}

		if (!is_transforming) {

			// A click must not change anything.
			if (e.PointDouble == box_drag.Start)
				return;

			StartTransform (document, is_copying);
		}

		ShapeBox box = LimitSize (box_drag.MoveTo (e.PointDouble, e.IsShiftPressed, e.IsAltPressed));

		UpdateTransform (document, box);
	}

	private static ShapeBox LimitSize (ShapeBox box)
		=> box with {
			Width = Math.CopySign (Math.Max (Math.Abs (box.Width), MINIMUM_SIZE), box.Width),
			Height = Math.CopySign (Math.Max (Math.Abs (box.Height), MINIMUM_SIZE), box.Height),
		};

	protected override void OnMouseUp (
		Document document,
		ToolMouseEventArgs e)
	{
		if (!using_mouse || e.MouseButton != drag_button)
			return;

		using_mouse = false;

		if (is_transforming)
			FinishTransform (document);

		UpdateCursor (handle.GetPartAt (e.PointDouble));
	}

	protected override bool OnKeyDown (
		Document document,
		ToolKeyEventArgs e)
	{
		if (using_mouse) // Don't handle the arrow keys while already interacting via the mouse.
			return base.OnKeyDown (document, e);

		if (e.IsAltPressed)
			return base.OnKeyDown (document, e);

		double distance = e.IsControlPressed ? 10 : 1;
		PointD movement;

		switch (e.Key.Value) {
			case Gdk.Constants.KEY_Left:
				movement = new (-distance, 0);
				break;
			case Gdk.Constants.KEY_Right:
				movement = new (distance, 0);
				break;
			case Gdk.Constants.KEY_Up:
				movement = new (0, -distance);
				break;
			case Gdk.Constants.KEY_Down:
				movement = new (0, distance);
				break;
			default:
				// Otherwise, let the key be handled elsewhere.
				return base.OnKeyDown (document, e);
		}

		if (!is_transforming) {

			if (GetBox (document) is not ShapeBox box)
				return true;

			current_box = box;
			box_drag = new BoxDrag (new (ShapeHandleAction.Move), box, PointD.Zero, handle.Pivot);
			StartTransform (document, copy: false);
		}

		UpdateTransform (document, current_box with { Center = current_box.Center + movement });

		return true;
	}

	protected override bool OnKeyUp (
		Document document,
		ToolKeyEventArgs e)
	{
		if (is_transforming && !using_mouse)
			FinishTransform (document);

		return base.OnKeyUp (document, e);
	}

	private void StartTransform (Document document, bool copy)
	{
		is_transforming = true;
		transform.InitIdentity ();
		OnStartTransform (document, copy);
	}

	private void UpdateTransform (Document document, ShapeBox box)
	{
		current_box = box;
		transform.InitMatrix (box_drag.Box.GetTransform (box));

		OnUpdateTransform (document, transform);

		document.Selection.TransformBox = box;

		RectangleI changedWindowArea = GetWindowArea ();
		handle.Box = box;
		handle.Active = true;
		document.Workspace.InvalidateWindowRect (changedWindowArea.Union (GetWindowArea ()));
	}

	private void FinishTransform (Document document)
	{
		OnFinishTransform (document, transform);

		is_transforming = false;
		UpdateHandle ();
	}

	protected abstract RectangleD GetSourceRectangle (Document document);

	/// <param name="copy">Whether the original content stays at its place.</param>
	protected virtual void OnStartTransform (Document document, bool copy)
	{ }

	/// <param name="transform">The change since the beginning.</param>
	protected virtual void OnUpdateTransform (
		Document document,
		Matrix transform)
	{ }

	protected virtual void OnFinishTransform (
		Document document,
		Matrix transform)
	{ }
}
