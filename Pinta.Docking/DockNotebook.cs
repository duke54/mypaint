//  
// Author:
//       Cameron White <cameronwhite91@gmail.com>
// 
// Copyright (c) 2020 Cameron White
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
using System.ComponentModel;
using System.Linq;
using Pinta.Core;

namespace Pinta.Docking;

public sealed class TabClosedEventArgs (IDockNotebookItem item) : CancelEventArgs
{
	public IDockNotebookItem Item { get; } = item;
}

public sealed class TabEventArgs (IDockNotebookItem? item) : EventArgs
{
	public IDockNotebookItem? Item { get; } = item;
}

public sealed class TabReorderedEventArgs (IDockNotebookItem item, int position) : EventArgs
{
	public IDockNotebookItem Item { get; } = item;
	public int Position { get; } = position;
}

/// <summary>
/// Shows one of several images. The images are chosen with the <see cref="ImageListBar"/>.
/// </summary>
public sealed class DockNotebook : Gtk.Box
{
	private readonly Adw.TabView tab_view;
	private readonly HashSet<IDockNotebookItem> items = [];

	public DockNotebook ()
	{
		Adw.TabView tabView = new () {
			Vexpand = true,
			Valign = Gtk.Align.Fill,
		};
		tabView.OnClosePage += TabView_OnClosePage;
		tabView.OnPageAttached += (_, args) => TabAdded?.Invoke (this, new TabEventArgs (FindItemForPage (args.Page)));
		tabView.OnPageReordered += (_, args) => {
			if (FindItemForPage (args.Page) is IDockNotebookItem item)
				TabReordered?.Invoke (this, new TabReorderedEventArgs (item, args.Position));
		};

		// The images have their own shortcut keys for the change to another image.
		tabView.Shortcuts = Adw.TabViewShortcuts.None;

		// --- Initialization (Gtk.Box)

		SetOrientation (Gtk.Orientation.Vertical);

		Append (tabView);

		// --- References to keep

		tab_view = tabView;

		// --- Further initialization

		// Emit an event when the current tab is changed.
		Adw.TabView.SelectedPagePropertyDefinition.Notify (tabView, TabView_TabChanged);
	}

	private void TabView_TabChanged (GObject.Object _, NotifySignalArgs __)
	{
		Adw.TabPage? page = tab_view.SelectedPage;
		IDockNotebookItem? item = FindItemForPage (page);
		ActiveTabChanged?.Invoke (this, new TabEventArgs (item));
	}

	private bool TabView_OnClosePage (Adw.TabView _, Adw.TabView.ClosePageSignalArgs args)
	{
		// Prompt the user to save unsaved changes before closing.

		Adw.TabPage page = args.Page;

		IDockNotebookItem item = FindItemForPage (page)!;

		TabClosedEventArgs close_args = new (item);

		TabClosed?.Invoke (this, close_args);

		tab_view.ClosePageFinish (page, !close_args.Cancel);

		if (!close_args.Cancel)
			RemoveItem (item);

		// Prevent the default close handler from running.
		return Gdk.Constants.EVENT_STOP;
	}

	/// <summary>
	/// Emitted after a tab was added.
	/// </summary>
	public event EventHandler<TabEventArgs>? TabAdded;

	/// <summary>
	/// Emitted after a tab was removed.
	/// </summary>
	public event EventHandler<TabEventArgs>? TabRemoved;

	/// <summary>
	/// Emitted after a tab was moved to another position.
	/// </summary>
	public event EventHandler<TabReorderedEventArgs>? TabReordered;

	/// <summary>
	/// Emitted when a tab is closed by the user.
	/// </summary>
	public event EventHandler<TabClosedEventArgs>? TabClosed;

	/// <summary>
	/// Emitted when switching to a different tab.
	/// </summary>
	public event EventHandler<TabEventArgs>? ActiveTabChanged;

	/// <summary>
	/// The items currently in the notebook.
	/// </summary>
	public IEnumerable<IDockNotebookItem> Items => items;

	/// <summary>
	/// Returns the active notebook item.
	/// </summary>
	public IDockNotebookItem? ActiveItem {
		get => FindItemForPage (tab_view.SelectedPage);
		set => tab_view.SelectedPage = tab_view.GetPage (value!.Widget);
	}

	/// <summary>
	/// Activates the tab on the right side of the active tab, or the first one if there are no more tabs.
	/// </summary>
	public void ActivateNextTab ()
	{
		if (tab_view.NPages > 1 && !tab_view.SelectNextPage ())
			tab_view.SelectedPage = tab_view.GetNthPage (0);
	}

	/// <summary>
	/// Activates the tab on the left side of the active tab, or the last one if there are no more tabs.
	/// </summary>
	public void ActivatePreviousTab ()
	{
		if (tab_view.NPages > 1 && !tab_view.SelectPreviousPage ())
			tab_view.SelectedPage = tab_view.GetNthPage (tab_view.NPages - 1);
	}

	public void AppendTab (IDockNotebookItem item)
	{
		// The events for the new page need the item.
		items.Add (item);

		Adw.TabPage page = tab_view.Append (item.Widget);
		page.Title = item.Label;
		// Update the tab's label when the document's title changes.
		item.LabelChanged += (o, args) => { page.Title = item.Label; };
	}

	public void RemoveTab (IDockNotebookItem item)
	{
		Adw.TabPage page = tab_view.GetPage (item.Widget);
		tab_view.ClosePage (page);
		RemoveItem (item);
	}

	private void RemoveItem (IDockNotebookItem item)
	{
		if (items.Remove (item))
			TabRemoved?.Invoke (this, new TabEventArgs (item));
	}

	/// <summary>
	/// Asks to close a tab. The user can still cancel this, for example if there are unsaved changes.
	/// </summary>
	public void RequestClose (IDockNotebookItem item)
		=> tab_view.ClosePage (tab_view.GetPage (item.Widget));

	/// <summary>
	/// Returns the position of the tab.
	/// </summary>
	public int GetPosition (IDockNotebookItem item)
		=> tab_view.GetPagePosition (tab_view.GetPage (item.Widget));

	/// <summary>
	/// Moves the tab to another position.
	/// </summary>
	public void MoveTab (IDockNotebookItem item, int position)
		=> tab_view.ReorderPage (tab_view.GetPage (item.Widget), position);

	private IDockNotebookItem? FindItemForPage (Adw.TabPage? page) => items.Where (i => i.Widget == page?.Child).FirstOrDefault ();
}
