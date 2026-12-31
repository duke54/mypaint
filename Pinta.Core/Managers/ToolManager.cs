//
// ToolManager.cs
//
// Author:
//       Jonathan Pobst <monkey@jpobst.com>
//
// Copyright (c) 2010 Jonathan Pobst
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
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;

namespace Pinta.Core;

public interface IToolService
{
	/// <summary>
	/// Adds a new tool to the tool box.
	/// </summary>
	void AddTool (BaseTool tool);

	/// <summary>
	/// Instructs the current tool to commit any work that is in a temporary state.
	/// </summary>
	void Commit ();

	/// <summary>
	/// Gets the currently selected tool.
	/// </summary>
	BaseTool? CurrentTool { get; }

	/// <summary>
	/// Performs the mouse down event for the currently selected tool.
	/// </summary>
	void DoMouseDown (Document document, ToolMouseEventArgs e);

	/// <summary>
	/// Gets the previously selected tool.
	/// </summary>
	BaseTool? PreviousTool { get; }

	/// <summary>
	/// Removes the first found tool of the specified type from tool box.
	/// </summary>
	void RemoveInstanceOfTool<T> () where T : BaseTool;

	/// <summary>
	/// Sets the current tool to the specified tool.
	/// </summary>
	void SetCurrentTool (BaseTool tool);

	/// <summary>
	/// Sets the current tool to the first tool with the specified tool type name, like
	/// 'PencilTool'. Returns a value indicating if tool was successfully changed.
	/// </summary>
	bool SetCurrentTool (string tool);

	/// <summary>
	/// Sets the current tool to the next tool with the specified shortcut.
	/// </summary>
	bool SetCurrentTool (Gdk.Key shortcut);
}

public sealed class ToolManager : IEnumerable<BaseTool>, IToolService
{
	private readonly SortedSet<BaseTool> tools = new (new ToolSorter ());

	private readonly WorkspaceManager workspace_manager;
	private readonly ChromeManager chrome_manager;
	public ToolManager (WorkspaceManager workspaceManager, ChromeManager chromeManager)
	{
		workspace_manager = workspaceManager;
		chrome_manager = chromeManager;

		// Before the active document has changed, the current tool should commit unfinished changes.
		workspace_manager.PreActiveDocumentChanged += (_, _) => Commit ();

		workspace_manager.DocumentActivated += (_, e) => {
			e.Document.History.HistoryItemAdded += (_, _) => UpdateFinishButton ();
			e.Document.History.ActionUndone += (_, _) => UpdateFinishButton ();
			e.Document.History.ActionRedone += (_, _) => UpdateFinishButton ();
		};
	}

	private const int PAN_STEP = 20;
	private const int LARGE_PAN_STEP = 10 * PAN_STEP;

	private bool is_panning;
	private MouseButton pan_button;
	private bool is_spacebar_pressed;
	private Gdk.Cursor? stored_cursor;

	/// <summary>
	/// Whether the canvas may scroll automatically during the current mouse drag.
	/// </summary>
	public bool AllowAutoScroll
		=> !is_panning && CurrentTool?.AllowAutoScroll == true;

	public event EventHandler<ToolEventArgs>? ToolAdded;
	public event EventHandler<ToolEventArgs>? ToolRemoved;

	public BaseTool? CurrentTool { get; private set; }

	public BaseTool? PreviousTool { get; private set; }

	public void AddTool (BaseTool tool)
	{
		tool.ToolItem.OnClicked += HandleToolBoxToolItemClicked;

		if (!tools.Add (tool))
			throw new Exception ("Attempted to add a duplicate tool");

		ToolAdded?.Invoke (this, new ToolEventArgs (tool));

		if (CurrentTool is null)
			SetCurrentTool (tool);
	}

	public void RemoveInstanceOfTool<T> () where T : BaseTool
	{
		T? tool =
			tools.OfType<T> ()
			.FirstOrDefault ();

		if (tool is null)
			return;

		tool.ToolItem.OnClicked -= HandleToolBoxToolItemClicked;
		tool.ToolItem.Active = false;
		tool.ToolItem.Sensitive = false;

		if (!tools.Remove (tool))
			throw new Exception ("Attempted to remove a tool that wasn't registered");

		// Are we trying to remove the current tool?
		if (CurrentTool == tool) {
			// Can we set it back to the previous tool?
			if (PreviousTool is not null && PreviousTool != CurrentTool)
				SetCurrentTool (PreviousTool);
			else if (tools.Count != 0)  // Any tool?
				SetCurrentTool (tools.First ());
			else {
				// There are no tools left.
				DeactivateTool (tool, null);
				PreviousTool = null;
				CurrentTool = null;
			}
		}

		ToolRemoved?.Invoke (this, new ToolEventArgs (tool));
	}

	private void HandleToolBoxToolItemClicked (object? sender, EventArgs e)
	{
		if (sender is not ToolBoxButton tb)
			return;

		BaseTool new_tool = tb.Tool;

		// Don't let the user unselect the current tool
		if (CurrentTool != null && new_tool.GetType ().Name == CurrentTool.GetType ().Name) {
			if (PreviousTool != CurrentTool)
				tb.Active = true;

			return;
		}

		SetCurrentTool (new_tool);
	}

	private BaseTool? FindTool (string name)
	{
		return tools.FirstOrDefault (t => string.Compare (name, t.GetType ().Name, true) == 0);
	}

	public void Commit ()
	{
		CurrentTool?.DoCommit (workspace_manager.ActiveDocumentOrDefault);
		UpdateFinishButton ();
	}

	public void SetCurrentTool (BaseTool tool)
	{
		// Bail if this is already the current tool
		if (CurrentTool == tool)
			return;

		// Unload previous tool if needed
		if (CurrentTool is not null) {
			PreviousTool = CurrentTool;
			DeactivateTool (PreviousTool, tool);
		}

		// Load new tool
		CurrentTool = tool;
		ActivityLog.Add ($"Tool: {tool.Name}");

		tool.ToolItem.Active = true;
		tool.DoActivated (workspace_manager.ActiveDocumentOrDefault);

		ToolSelector.ShowTool (tool);

		chrome_manager.ToolToolBar.Append (ToolLabel);
		chrome_manager.ToolToolBar.Append (ToolSelector);
		chrome_manager.ToolToolBar.Append (ToolSeparator);

		chrome_manager.ToolToolBar.Append (ToolWidgetsScroll);
		tool.DoBuildToolBar (ToolWidgetsBox);

		chrome_manager.ToolToolBar.Append (FinishButton);
		UpdateFinishButton ();

		workspace_manager.Invalidate ();
		chrome_manager.SetStatusBarText ($" {tool.Name}: {tool.StatusBarText}");

		// Otherwise, a widget in the toolbar of the new tool could receive the focus from the previous toolbar.
		workspace_manager.ActiveDocumentOrDefault?.Workspace.GrabFocusToCanvas ();
	}

	public bool SetCurrentTool (string tool)
	{
		if (FindTool (tool) is not BaseTool t)
			return false;

		SetCurrentTool (t);
		return true;
	}

	public bool SetCurrentTool (Gdk.Key shortcut)
	{
		if (FindNextTool (shortcut) is not BaseTool tool)
			return false;

		SetCurrentTool (tool);
		return true;
	}

	private BaseTool? FindNextTool (Gdk.Key shortcut)
	{
		// Find all tools with this shortcut
		var shortcut_tools =
			tools
			.Where (t => t.ShortcutKey.ToUpper () == shortcut.ToUpper ())
			.ToImmutableArray ();

		// No tools with this shortcut, bail
		if (shortcut_tools.Length == 0)
			return null;

		// Only one option, return it
		if (shortcut_tools.Length == 1 || CurrentTool is null)
			return shortcut_tools.First ();

		// Get the tool after the currently selected tool
		int next_index = shortcut_tools.IndexOf (CurrentTool) + 1;

		// Wrap if we're past the final tool
		if (next_index >= shortcut_tools.Length)
			next_index = 0;

		return shortcut_tools[next_index];
	}

	private void DeactivateTool (BaseTool tool, BaseTool? newTool)
	{
		ToolWidgetsBox.RemoveAll ();
		chrome_manager.ToolToolBar.RemoveAll ();

		tool.DoDeactivated (workspace_manager.ActiveDocumentOrDefault, newTool);
		tool.ToolItem.Active = false;
	}

	public void DoMouseDown (Document document, ToolMouseEventArgs args)
	{
		if (!TryMouseDownPanOverride (document, args))
			CurrentTool?.DoMouseDown (document, args);
	}

	public void DoMouseMove (Document document, ToolMouseEventArgs args)
	{
		if (!TryMouseMovePanOverride (document, args))
			CurrentTool?.DoMouseMove (document, args);
	}

	public void DoMouseUp (Document document, ToolMouseEventArgs args)
	{
		if (TryMouseUpPanOverride (document, args))
			return;

		CurrentTool?.DoMouseUp (document, args);
		UpdateFinishButton ();
	}

	public bool DoKeyDown (Document document, ToolKeyEventArgs args)
	{
		if (TryKeyDownPanOverride (document, args))
			return true;

		bool result = CurrentTool?.DoKeyDown (document, args) ?? false;
		UpdateFinishButton ();
		return result;
	}

	public bool DoKeyUp (Document document, ToolKeyEventArgs args)
	{
		if (is_spacebar_pressed && args.Key.Value == Gdk.Constants.KEY_space) {
			ReleaseSpacebar ();
			return true;
		}

		return CurrentTool?.DoKeyUp (document, args) ?? false;
	}

	/// <summary>
	/// While the spacebar is pressed, the canvas can be moved with the mouse or with the arrow keys.
	/// </summary>
	private bool TryKeyDownPanOverride (Document document, ToolKeyEventArgs args)
	{
		if (args.Key.Value == Gdk.Constants.KEY_space) {

			if (CurrentTool is null || CurrentTool.UsesSpacebar || args.IsControlPressed || args.IsAltPressed)
				return false;

			// This is also called repeatedly while the key is pressed.
			if (is_spacebar_pressed || !TryGetPanTool (out BaseTool? pan))
				return true;

			is_spacebar_pressed = true;

			if (!is_panning) {
				stored_cursor = document.Workspace.Canvas.Cursor;
				document.Workspace.Canvas.Cursor = pan.DefaultCursor;
			}

			return true;
		}

		if (!is_spacebar_pressed)
			return false;

		int step = args.IsControlPressed ? LARGE_PAN_STEP : PAN_STEP;

		PointI? movement = args.Key.Value switch {
			Gdk.Constants.KEY_Left or Gdk.Constants.KEY_KP_Left => new (-step, 0),
			Gdk.Constants.KEY_Right or Gdk.Constants.KEY_KP_Right => new (step, 0),
			Gdk.Constants.KEY_Up or Gdk.Constants.KEY_KP_Up => new (0, -step),
			Gdk.Constants.KEY_Down or Gdk.Constants.KEY_KP_Down => new (0, step),
			_ => null,
		};

		if (movement is not PointI delta)
			return false;

		document.Workspace.ScrollCanvas (delta);
		return true;
	}

	/// <summary>
	/// Has to be called if the window can't receive the release of the spacebar.
	/// </summary>
	public void ReleaseSpacebar ()
	{
		if (!is_spacebar_pressed)
			return;

		is_spacebar_pressed = false;

		if (!is_panning && workspace_manager.HasOpenDocuments)
			workspace_manager.ActiveWorkspace.Canvas.Cursor = stored_cursor;
	}

	public void DoAfterSave (Document document)
		=> CurrentTool?.DoAfterSave (document);

	public Task<bool> DoHandlePaste (Document document, Gdk.Clipboard clipboard)
		=> CurrentTool?.DoHandlePaste (document, clipboard) ?? Task.FromResult (false);

	public IEnumerator<BaseTool> GetEnumerator ()
		=> tools.GetEnumerator ();

	System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator ()
		=> tools.GetEnumerator ();

	private bool TryMouseDownPanOverride (Document document, ToolMouseEventArgs args)
	{
		if (is_panning)
			return true;

		bool usesPanTool = args.MouseButton == MouseButton.Middle || (is_spacebar_pressed && args.MouseButton == MouseButton.Left);

		if (!usesPanTool || !TryGetPanTool (out BaseTool? pan))
			return false;

		is_panning = true;
		pan_button = args.MouseButton;

		// The spacebar has already changed the cursor.
		if (!is_spacebar_pressed)
			stored_cursor = document.Workspace.Canvas.Cursor;

		document.Workspace.Canvas.Cursor = pan.DefaultCursor;
		pan.DoMouseDown (document, args);
		return true;
	}

	private bool TryMouseMovePanOverride (Document document, ToolMouseEventArgs args)
	{
		if (!TryGetPanTool (out var pan))
			return false;

		if (is_panning)
			pan.DoMouseMove (document, args);

		// The tool must not change the cursor while the spacebar is pressed.
		return is_panning || is_spacebar_pressed;
	}

	private bool TryMouseUpPanOverride (Document document, ToolMouseEventArgs args)
	{
		if (!is_panning || !TryGetPanTool (out var pan))
			return false;

		// Ignore the release of any other mouse button
		if (args.MouseButton != pan_button)
			return true;

		is_panning = false;
		pan.DoMouseUp (document, args);
		document.Workspace.Canvas.Cursor = is_spacebar_pressed ? pan.DefaultCursor : stored_cursor;
		return true;
	}

	private bool TryGetPanTool ([NotNullWhen (true)] out BaseTool? tool)
	{
		tool = FindTool ("PanTool");

		return tool is not null;
	}

	private sealed class ToolSorter : Comparer<BaseTool>
	{
		public override int Compare (BaseTool? x, BaseTool? y)
		{
			int result = (x?.Priority ?? 0) - (y?.Priority ?? 0);

			if (result != 0)
				return result;

			// If two tools have the same priority, sort by type name so that both tools can still
			// be inserted into the set.
			string x_type = x?.GetType ().AssemblyQualifiedName ?? string.Empty;
			string y_type = y?.GetType ().AssemblyQualifiedName ?? string.Empty;
			return x_type.CompareTo (y_type);
		}
	}

	private Gtk.Label? tool_label;
	private ToolSelectorButton? tool_selector;
	private Gtk.Separator? tool_sep;
	private Gtk.Box? tool_widgets_box;
	private Gtk.ScrolledWindow? tool_widgets_scroll;
	private Gtk.Button? finish_button;

	private Gtk.Label ToolLabel => tool_label ??= CreateToolLabel ();
	private ToolSelectorButton ToolSelector => tool_selector ??= new ToolSelectorButton (this);
	private Gtk.Separator ToolSeparator => tool_sep ??= GtkExtensions.CreateToolBarSeparator ();
	private Gtk.Box ToolWidgetsBox => tool_widgets_box ??= Gtk.Box.New (Gtk.Orientation.Horizontal, 0);
	// Scroll the toolbar contents if they are very long (e.g. the line/curve tool).
	private Gtk.ScrolledWindow ToolWidgetsScroll
		=> tool_widgets_scroll ??= new Gtk.ScrolledWindow () {
			Child = ToolWidgetsBox,
			HscrollbarPolicy = Gtk.PolicyType.Automatic,
			VscrollbarPolicy = Gtk.PolicyType.Never,
			HasFrame = false,
			OverlayScrolling = true,
			WindowPlacement = Gtk.CornerType.BottomRight,
			PropagateNaturalWidth = true,
			Halign = Gtk.Align.Fill,
		};

	/// <summary>
	/// A button that ends the editing of the last change. It is only visible if there is such a change.
	/// </summary>
	private Gtk.Button FinishButton => finish_button ??= CreateFinishButton ();

	private Gtk.Button CreateFinishButton ()
	{
		Gtk.Box content = Gtk.Box.New (Gtk.Orientation.Horizontal, 6);
		content.Append (Gtk.Image.NewFromIconName (Pinta.Resources.Icons.ToolFinish));
		content.Append (Gtk.Label.New (Translations.GetString ("Finish")));

		Gtk.Button result = Gtk.Button.New ();
		result.Child = content;
		result.TooltipText = Translations.GetString ("End the editing of the last change (Enter)");
		result.AddCssClass (AdwaitaStyles.Flat);
		result.FocusOnClick = false;
		result.MarginStart = 6;

		result.OnClicked += (_, _) => {
			Commit ();
			workspace_manager.ActiveDocumentOrDefault?.Workspace.GrabFocusToCanvas ();
		};

		return result;
	}

	private void UpdateFinishButton ()
	{
		// The button doesn't exist before the first tool is selected.
		if (finish_button is not null)
			finish_button.Visible = CurrentTool?.HasUnfinishedChanges == true;
	}

	private Gtk.Label CreateToolLabel ()
	{
		// Translators: The letter after the underscore opens the list of the tools together with the Alt key.
		Gtk.Label result = Gtk.Label.NewWithMnemonic (Translations.GetString ("_Tool:"));
		result.MnemonicWidget = ToolSelector;
		result.MarginStart = result.MarginEnd = 6;
		return result;
	}
}
