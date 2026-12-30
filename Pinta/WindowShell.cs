// 
// WindowShell.cs
//  
// Author:
//       Jonathan Pobst <monkey@jpobst.com>
// 
// Copyright (c) 2011 Jonathan Pobst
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

using Pinta.Core;
using Pinta.Resources;

namespace Pinta;

/// <summary>
/// Creates the main window and the areas for its parts.
/// </summary>
public sealed class WindowShell
{
	private readonly Gtk.ApplicationWindow app_window;
	private readonly Gtk.Box shell_layout;

	public WindowShell (
		Gtk.Application app,
		string name,
		string title,
		int width,
		int height,
		bool maximize)
	{
		shell_layout = Gtk.Box.New (Gtk.Orientation.Vertical, 0);

		// The window has the title bar of the desktop. The menu bar is a part of the
		// window unless there is a global menu (e.g. macOS).
		app_window = Gtk.ApplicationWindow.New (app);
		app_window.SetChild (shell_layout);

		app_window.Name = name;
		app_window.Title = title;
		app_window.DefaultWidth = width;
		app_window.DefaultHeight = height;
		app_window.Resizable = true;

		if (maximize)
			app_window.Maximize ();

		app_window.Present ();
	}

	public Gtk.ApplicationWindow Window => app_window;

	/// <summary>
	/// Creates the area above the options of the tool. The menu bar and the toolbar are on the left side, the buttons for
	/// the floating windows are on the right side, and the image list uses the remaining space.
	/// </summary>
	/// <param name="menuBar">null if the menu is not a part of the window</param>
	public void CreateMainBars (Gtk.Widget? menuBar, Gtk.Widget toolBar, Gtk.Widget imageList, Gtk.Widget windowButtons)
	{
		Gtk.Box commandBox = Gtk.Box.New (Gtk.Orientation.Vertical, 0);
		commandBox.Valign = Gtk.Align.Center;

		if (menuBar is not null)
			commandBox.Append (menuBar);

		commandBox.Append (toolBar);

		windowButtons.Valign = Gtk.Align.Start;

		Gtk.Box result = GtkExtensions.BoxHorizontal ([commandBox, imageList, windowButtons]);

		// The window buttons stay on the right side if there is no image list.
		Gtk.Box filler = Gtk.Box.New (Gtk.Orientation.Horizontal, 0);
		filler.Hexpand = true;
		imageList.BindProperty (
			Gtk.Widget.VisiblePropertyDefinition.UnmanagedName,
			filler,
			Gtk.Widget.VisiblePropertyDefinition.UnmanagedName,
			GObject.BindingFlags.SyncCreate | GObject.BindingFlags.InvertBoolean);
		result.InsertChildAfter (filler, imageList);

		result.AddCssClass (Styles.MainBars);
		shell_layout.Append (result);
	}

	/// <summary>
	/// Creates the row for the options of the current tool.
	/// </summary>
	public Gtk.Box CreateToolOptionsBar (string name)
	{
		Gtk.Box result = GtkExtensions.CreateToolBar ();
		result.Name = name;
		result.AddCssClass (Styles.ToolOptions);

		shell_layout.Append (result);

		return result;
	}

	/// <summary>
	/// Adds a widget below all of the previous widgets.
	/// </summary>
	public void Append (Gtk.Widget widget)
		=> shell_layout.Append (widget);
}
