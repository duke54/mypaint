// 
// DocumentHistory.cs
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

namespace Pinta.Core;

public sealed class DocumentHistory
{
	private readonly EditActions edit;

	private readonly Document document;

	private readonly List<BaseHistoryItem> history = [];
	private int clean_pointer = -1;

	public event EventHandler<HistoryItemAddedEventArgs>? HistoryItemAdded;
	public event EventHandler? ActionUndone;
	public event EventHandler? ActionRedone;

	internal DocumentHistory (
		EditActions edit,
		Document document)
	{
		this.edit = edit;
		this.document = document;
	}

	public bool CanRedo => Pointer < history.Count - 1;
	public bool CanUndo => Pointer > 0;

	public BaseHistoryItem? Current =>
		Pointer switch {
			> -1 when Pointer < history.Count => history[Pointer],
			_ => null
		};

	public int Pointer { get; private set; } = -1;

	public IEnumerable<BaseHistoryItem> Items => history;

	public void PushNewItem (BaseHistoryItem newItem)
	{
		// Remove all old redos starting from the end of the list
		for (var i = history.Count - 1; i >= 0; i--) {
			var item = history[i];

			if (item.State == HistoryItemState.Redo)
				history.RemoveAt (i);
			else if (item.State == HistoryItemState.Undo)
				break;
		}

		history.Add (newItem);
		ActivityLog.Add ($"Changed: {newItem.Text}");
		Pointer = history.Count - 1;

		if (newItem.CausesDirty)
			document.IsDirty = true;

		if (history.Count > 1)
			edit.Undo.Sensitive = true;

		edit.Redo.Sensitive = false;

		ReduceMemory ();

		HistoryItemAdded?.Invoke (this, new HistoryItemAddedEventArgs (newItem));
	}

	/// <summary>
	/// The number of steps in both directions that can be undone or redone without reading a file.
	/// </summary>
	private const int FAST_STEPS = 3;

	/// <summary>
	/// Only the steps near the current one stay in memory. All other steps have left this range before,
	/// so that it is sufficient to look at the ones next to it.
	/// </summary>
	private void ReduceMemory ()
	{
		int earlier = Pointer - FAST_STEPS;
		if (earlier >= 0)
			history[earlier].ReduceMemory ();

		int later = Pointer + FAST_STEPS + 1;
		if (later < history.Count)
			history[later].ReduceMemory ();
	}

	public void Undo ()
	{
		if (Pointer < 0)
			throw new InvalidOperationException ("Undo stack is empty");

		var item = history[Pointer];
		ActivityLog.Add ($"Undone: {item.Text}");
		item.Undo ();
		item.State = HistoryItemState.Redo;

		if (item.CausesDirty)
			document.IsDirty = true;

		Pointer--;

		if (Pointer == clean_pointer)
			document.IsDirty = false;

		if (Pointer == 0)
			edit.Undo.Sensitive = false;

		edit.Redo.Sensitive = true;

		ReduceMemory ();

		ActionUndone?.Invoke (this, EventArgs.Empty);
	}

	public void Redo ()
	{
		if (Pointer >= history.Count - 1)
			throw new InvalidOperationException ("Redo stack is empty");

		Pointer++;

		var item = history[Pointer];
		ActivityLog.Add ($"Redone: {item.Text}");
		item.Redo ();
		item.State = HistoryItemState.Undo;

		if (Pointer == history.Count - 1)
			edit.Redo.Sensitive = false;

		if (Pointer == clean_pointer)
			document.IsDirty = false;
		else if (item.CausesDirty)
			document.IsDirty = true;

		if (history.Count > 1)
			edit.Undo.Sensitive = true;

		ReduceMemory ();

		ActionRedone?.Invoke (this, EventArgs.Empty);
	}

	/// <summary>
	/// Mark the document as being clean at the current point in the history stack.
	/// This might be used after e.g. saving the document to disk.
	/// The document's IsDirty property is also set to false.
	/// </summary>
	public void SetClean ()
	{
		clean_pointer = Pointer;
		document.IsDirty = false;
	}

	/// <summary>
	/// Mark the document history as being dirty. No matter where we are in the history
	/// stack the user will be prompted to Save if the document is closed.
	/// </summary>
	public void SetDirty ()
	{
		clean_pointer = -1;
		document.IsDirty = true;
	}

	public void Clear ()
	{
		history.Clear ();
		Pointer = -1;
		clean_pointer = -1;

		document.IsDirty = false;

		edit.Redo.Sensitive = false;
		edit.Undo.Sensitive = false;
	}
}
