// 
// FileActions.cs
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
using System.Linq;
using System.Threading.Tasks;

namespace Pinta.Core;

public sealed class FileActions
{
	public Command New { get; }
	public Command NewScreenshot { get; }
	public Command Open { get; }
	public Command ClearRecentFiles { get; }
	public Command Close { get; }
	public Command Save { get; }
	public Command SaveAs { get; }
	public Command CopyPath { get; }
	public Command OpenContainingFolder { get; }
	public Command Print { get; }

	/// <summary>
	/// Opens a recently-used file. The parameter is the URI of the file.
	/// </summary>
	public Gio.SimpleAction OpenRecent { get; }

	/// <summary>
	/// The recently-used files, which are updated whenever the list changes.
	/// </summary>
	public Gio.Menu OpenRecentMenu { get; } = Gio.Menu.New ();

	/// <remarks>
	/// The returned value is
	/// <see langword="true" /> if was save succeeded
	/// and
	/// <see langword="false" /> otherwise
	/// </remarks>
	public event AsyncEventHandler<FileActions, DocumentSaveEventArgs>.Returning<bool>? SaveDocument;

	private readonly SystemManager system;
	private readonly AppActions app;
	private readonly WindowActions window;
	public FileActions (SystemManager system, AppActions app, WindowActions window)
	{
		New = new Command (
			"new",
			Translations.GetString ("New..."),
			null,
			Resources.Icons.FileNew,
			shortcuts: ["<Primary>N"]
		) { ShortLabel = Translations.GetString ("New") };

		NewScreenshot = new Command (
			"NewScreenshot",
			Translations.GetString ("New Screenshot..."),
			null,
			Resources.StandardIcons.ViewFullscreen);

		Open = new Command (
			"open",
			Translations.GetString ("Open..."),
			null,
			Resources.Icons.FileOpen,
			shortcuts: ["<Primary>O"]
		) { ShortLabel = Translations.GetString ("Open") };

		OpenRecent = Gio.SimpleAction.New ("openrecent", GLib.VariantType.String);

		ClearRecentFiles = new Command (
			"clearrecentfiles",
			Translations.GetString ("Clear This List"),
			null,
			null);

		Close = new Command (
			"close",
			Translations.GetString ("Close"),
			null,
			Resources.StandardIcons.WindowClose,
			shortcuts: ["<Primary>W"]);

		Save = new Command (
			"save",
			Translations.GetString ("Save"),
			null,
			Resources.Icons.FileSave,
			shortcuts: ["<Primary>S"]);

		SaveAs = new Command (
			"saveAs",
			Translations.GetString ("Save As..."),
			null,
			Resources.Icons.FileSaveAs,
			shortcuts: ["<Primary><Shift>S"]);

		CopyPath = new Command (
			"copypath",
			Translations.GetString ("Copy Path"),
			null,
			null);

		OpenContainingFolder = new Command (
			"opencontainingfolder",
			Translations.GetString ("Open Containing Folder"),
			null,
			null);

		Print = new Command (
			"print",
			Translations.GetString ("Print"),
			null,
			Resources.StandardIcons.DocumentPrint);

		this.system = system;
		this.app = app;
		this.window = window;
	}

	public void RegisterActions (Gtk.Application application, Gio.Menu menu)
	{
		bool isMac = system.OperatingSystem == OS.Mac;

		Gio.Menu save_section = Gio.Menu.New ();
		save_section.AppendItem (Save.CreateMenuItem ());
		save_section.AppendItem (SaveAs.CreateMenuItem ());
		save_section.AppendItem (window.SaveAll.CreateMenuItem ());

		Gio.Menu acquire_menu = Gio.Menu.New ();
		acquire_menu.AppendItem (NewScreenshot.CreateMenuItem ());

		Gio.Menu close_section = Gio.Menu.New ();
		close_section.AppendItem (Close.CreateMenuItem ());
		if (!isMac) close_section.AppendItem (app.Exit.CreateMenuItem ()); // This is part of the application menu on macOS

		menu.AppendItem (New.CreateMenuItem ());
		menu.AppendItem (Open.CreateMenuItem ());
		menu.AppendSubmenu (Translations.GetString ("Open Recent"), OpenRecentMenu);
		// Translators: This menu contains the ways to create an image from other sources than files, e.g. a screenshot.
		menu.AppendSubmenu (Translations.GetString ("Acquire"), acquire_menu);
		menu.AppendSection (null, save_section);
		menu.AppendSection (null, close_section);
#if false
		// Printing is disabled for now until it is fully functional.
		menu.Append (Print.CreateAcceleratedMenuItem (Gdk.Key.P, Gdk.ModifierType.ControlMask));
		menu.AppendSeparator ();
#endif
		application.AddCommands ([
			New,
			NewScreenshot,
			Open,
			ClearRecentFiles,

			Save,
			SaveAs,

			CopyPath,
			OpenContainingFolder,

			Close]);

		application.AddAction (OpenRecent);

		if (!isMac)
			application.AddCommand (app.Exit); // This is part of the application menu on macOS
	}

	public void RegisterHandlers () { }

	/// <summary>
	/// Creates the menu for the tab of an image. The commands use the active image.
	/// </summary>
	public Gio.Menu CreateTabMenu ()
	{
		Gio.Menu save_section = Gio.Menu.New ();
		save_section.AppendItem (Save.CreateMenuItem ());
		save_section.AppendItem (SaveAs.CreateMenuItem ());

		Gio.Menu path_section = Gio.Menu.New ();
		path_section.AppendItem (CopyPath.CreateMenuItem ());
		path_section.AppendItem (OpenContainingFolder.CreateMenuItem ());

		Gio.Menu close_section = Gio.Menu.New ();
		close_section.AppendItem (Close.CreateMenuItem ());

		Gio.Menu menu = Gio.Menu.New ();
		menu.AppendSection (null, save_section);
		menu.AppendSection (null, path_section);
		menu.AppendSection (null, close_section);
		return menu;
	}

	/// <returns>
	/// <see langword="true"/> if the save succeeded,
	/// <see langword="false"/> otherwise (for example, if it was canceled)
	/// </returns>
	internal async Task<bool> RaiseSaveDocument (Document document, bool saveAs)
	{
		if (SaveDocument is null)
			throw new InvalidOperationException ("GUI is not handling Workspace.SaveDocument");

		DocumentSaveEventArgs e = new (document, saveAs);
		var results = await SaveDocument.InvokeSequential (this, e);
		return results.All (succeeded => succeeded);
	}
}
