// 
// RecentFileManager.cs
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
using Gtk;

namespace Pinta.Core;

public sealed class RecentFileManager
{
	/// <summary>
	/// The number of files that are kept in the list of recently-used files.
	/// </summary>
	public const int MaximumFileCount = 10;

	private readonly List<string> file_uris = [];

	private Gio.File? last_dialog_directory;

	public RecentFileManager ()
	{
		last_dialog_directory = DefaultDialogDirectory;
	}

	public Gio.File? LastDialogDirectory {
		get => last_dialog_directory;
		set {
			// The file chooser dialog may return null for the current folder in certain cases,
			// such as the Recently Used pane in the Gnome file chooser.
			if (value != null)
				last_dialog_directory = value;
		}
	}

	public Gio.File? DefaultDialogDirectory {
		get {
			string path = System.Environment.GetFolderPath (Environment.SpecialFolder.MyPictures);
			return !string.IsNullOrEmpty (path) ? Gio.FileHelper.NewForPath (path) : null;
		}
	}

	/// <summary>
	/// Returns a directory for use in a dialog. The last dialog directory is
	/// returned if it exists, otherwise the default directory is used.
	/// </summary>
	public Gio.File? GetDialogDirectory ()
	{
		return (last_dialog_directory != null && last_dialog_directory.QueryExists (null)) ? last_dialog_directory : DefaultDialogDirectory;
	}

	/// <summary>
	/// The URIs of the recently-used files. The most recent file comes first.
	/// </summary>
	public IReadOnlyList<string> FileUris => file_uris;

	/// <summary>
	/// Raised when the list of recently-used files has changed.
	/// </summary>
	public event EventHandler? FilesChanged;

	/// <summary>
	/// Add a file to the list of recently-used files.
	/// </summary>
	public void AddFile (Gio.File file)
	{
		string uri = file.GetUri ();
		AddUri (uri);
		RecentManager.GetDefault ().AddItem (uri);
	}

	internal void AddUri (string uri)
	{
		file_uris.Remove (uri);
		file_uris.Insert (0, uri);

		if (file_uris.Count > MaximumFileCount)
			file_uris.RemoveRange (MaximumFileCount, file_uris.Count - MaximumFileCount);

		FilesChanged?.Invoke (this, EventArgs.Empty);
	}

	/// <summary>
	/// Removes a file from the list of recently-used files, for example because it no longer exists.
	/// </summary>
	public void RemoveUri (string uri)
	{
		if (file_uris.Remove (uri))
			FilesChanged?.Invoke (this, EventArgs.Empty);
	}

	public void ClearFiles ()
	{
		file_uris.Clear ();
		FilesChanged?.Invoke (this, EventArgs.Empty);
	}

	/// <summary>
	/// Restores the list of recently-used files from the text created by SerializeFiles.
	/// </summary>
	public void LoadFiles (string serialized)
	{
		file_uris.Clear ();

		foreach (string uri in serialized.Split (' ', StringSplitOptions.RemoveEmptyEntries)) {
			if (file_uris.Count == MaximumFileCount)
				break;

			if (!file_uris.Contains (uri))
				file_uris.Add (uri);
		}

		FilesChanged?.Invoke (this, EventArgs.Empty);
	}

	/// <summary>
	/// Converts the list of recently-used files to text. Spaces are always escaped
	/// in a URI, so they can be used to separate the files.
	/// </summary>
	public string SerializeFiles ()
		=> string.Join (' ', file_uris);
}
