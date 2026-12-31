//
// TextEngine.cs
//
// Author:
//       Olivier Dufour <olivier.duff@gmail.com>
//
// Copyright (c) 2010 Olivier Dufour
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
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Pinta.Core;

/// <summary>
/// A text editor with a cursor and a selection, in which each character has a format.
/// </summary>
public sealed partial class TextEngine
{
	private const char LINE_BREAK = '\n';

	/// <summary>
	/// The text, in which the lines are separated by <see cref="LINE_BREAK"/>.
	/// </summary>
	private string text;

	/// <summary>
	/// The format of each character of the text, including the line breaks.
	/// </summary>
	private readonly List<TextFormat> formats;

	/// <summary>
	/// The index of the character after the cursor.
	/// </summary>
	private int cursor;

	/// <summary>
	/// The other end of the selection. If nothing is selected, this is the position of the cursor.
	/// </summary>
	private int anchor;

	public TextEngine ()
		: this ([string.Empty])
	{ }

	public TextEngine (IEnumerable<string> lines)
	{
		text = string.Join (LINE_BREAK, lines);
		formats = [.. Enumerable.Repeat (TextFormat.Default, text.Length)];
		TypingFormat = TextFormat.Default;
	}

	/// <summary>
	/// Creates an independent copy.
	/// </summary>
	public TextEngine Clone ()
	{
		TextEngine result = new ();
		result.SetContent (Content, TypingFormat);
		result.cursor = cursor;
		result.anchor = anchor;
		result.TypingFormat = TypingFormat;
		return result;
	}

	/// <summary>
	/// The format of characters that are inserted. It follows the character before the cursor.
	/// </summary>
	public TextFormat TypingFormat { get; private set; }

	/// <summary>
	/// The text with its formats.
	/// </summary>
	public TextContent Content => TextContent.Create (text, formats);

	public bool IsEmpty => text.Length == 0;

	public bool HasSelection => anchor != cursor;

	public string SelectedText => text[SelectionStart..SelectionEnd];

	public TextPosition CurrentPosition => ToPosition (cursor);

	public string[] Lines => text.Split (LINE_BREAK);

	public int LineCount => 1 + text.Count (c => c == LINE_BREAK);

	private int SelectionStart => Math.Min (cursor, anchor);
	private int SelectionEnd => Math.Max (cursor, anchor);

	public override string ToString ()
		=> string.Join (Environment.NewLine, Lines);

	/// <summary>
	/// The parts of the lines that are selected.
	/// </summary>
	public IReadOnlyList<(TextPosition Start, TextPosition End)> SelectionRegions {
		get {
			if (!HasSelection)
				return [];

			List<(TextPosition, TextPosition)> regions = [];
			string[] lines = Lines;
			TextPosition start = ToPosition (SelectionStart);
			TextPosition end = ToPosition (SelectionEnd);

			for (int line = start.Line; line <= end.Line; line++) {
				regions.Add ((
					new TextPosition (line, line == start.Line ? start.Offset : 0),
					new TextPosition (line, line == end.Line ? end.Offset : lines[line].Length)));
			}

			return regions;
		}
	}

	/// <summary>
	/// Replaces the text. The cursor is placed at the end of the part that is different.
	/// </summary>
	/// <param name="typingFormat">The format of characters that are inserted if the text is empty.</param>
	public void SetContent (TextContent content, TextFormat typingFormat)
	{
		string old = text;

		text = content.Text;
		formats.Clear ();
		foreach (TextRun run in content.Runs)
			formats.AddRange (Enumerable.Repeat (run.Format, run.Text.Length));

		int equalAtEnd = 0;
		int limit = Math.Min (old.Length, text.Length);
		while (equalAtEnd < limit && old[^(equalAtEnd + 1)] == text[^(equalAtEnd + 1)])
			equalAtEnd++;

		cursor = old == text ? Math.Min (cursor, text.Length) : text.Length - equalAtEnd;
		TypingFormat = typingFormat;
		ClearSelection ();
	}

	public void SetCursorPosition (TextPosition position, bool clearSelection)
	{
		cursor = ToIndex (position);

		if (clearSelection)
			ClearSelection ();
		else
			UpdateTypingFormat ();
	}

	#region Formats

	/// <summary>
	/// The format of the selected text, or of the text at the cursor if nothing is selected.
	/// </summary>
	public TextFormat CurrentFormat => HasSelection ? formats[SelectionStart] : TypingFormat;

	/// <summary>
	/// Changes the format of the selected text, or of the whole text if nothing is selected.
	/// </summary>
	public void ChangeFormat (Func<TextFormat, TextFormat> change)
	{
		int start = HasSelection ? SelectionStart : 0;
		int end = HasSelection ? SelectionEnd : text.Length;

		// Successive characters with the same format share one object.
		TextFormat? last = null;
		TextFormat? lastChanged = null;

		for (int i = start; i < end; i++) {

			if (lastChanged is null || formats[i] != last) {
				last = formats[i];
				lastChanged = change (last);
			}

			formats[i] = lastChanged;
		}

		TypingFormat = change (TypingFormat);
	}

	private void UpdateTypingFormat ()
	{
		if (text.Length == 0)
			return;

		// At the beginning of a line, the first character of this line is more relevant than the line break.
		bool isLineStart = cursor == 0 || text[cursor - 1] == LINE_BREAK;
		bool isLineEnd = cursor == text.Length || text[cursor] == LINE_BREAK;

		TypingFormat = formats[isLineStart && !isLineEnd ? cursor : Math.Max (cursor - 1, 0)];
	}

	#endregion

	#region Changes

	/// <summary>
	/// Replaces the selected text, or inserts the text at the cursor.
	/// </summary>
	/// <param name="str">The text. It can have several lines.</param>
	public void InsertText (string str)
	{
		TextFormat format = CurrentFormat;

		DeleteSelection ();

		str = str.ReplaceLineEndings (LINE_BREAK.ToString ());
		text = text.Insert (cursor, str);
		formats.InsertRange (cursor, Enumerable.Repeat (format, str.Length));
		cursor += str.Length;
		anchor = cursor;
		TypingFormat = format;
	}

	public void PerformEnter ()
		=> InsertText (LINE_BREAK.ToString ());

	public void PerformBackspace (bool control)
	{
		if (DeleteSelection ())
			return;

		TextPosition position = ToPosition (cursor);
		int start;

		if (position.Offset == 0) {
			// Join the line with the previous line.
			start = Math.Max (cursor - 1, 0);
		} else if (control) {
			start = ToIndex (position.WithOffset (FindPreviousWordOffset (Lines[position.Line], position.Offset)));
		} else {
			start = FindPreviousTextElement (position);
		}

		Delete (start, cursor);
	}

	public void PerformDelete ()
	{
		if (DeleteSelection ())
			return;

		if (cursor < text.Length)
			Delete (cursor, FindNextTextElement (ToPosition (cursor)));
	}

	/// <returns>Whether text was selected.</returns>
	public bool DeleteSelection ()
	{
		if (!HasSelection)
			return false;

		Delete (SelectionStart, SelectionEnd);
		return true;
	}

	private void Delete (int start, int end)
	{
		// If everything is deleted, the format is kept for the next text.
		TextFormat format = start < end ? formats[start] : TypingFormat;

		text = text.Remove (start, end - start);
		formats.RemoveRange (start, end - start);
		cursor = start;
		TypingFormat = format;
		ClearSelection ();
	}

	#endregion

	#region Cursor

	public void SelectAll ()
	{
		anchor = 0;
		cursor = text.Length;
		UpdateTypingFormat ();
	}

	/// <summary>
	/// Selects the word at the cursor, or the characters between two words.
	/// </summary>
	public void SelectWord ()
	{
		TextPosition position = ToPosition (cursor);
		string line = Lines[position.Line];

		Match? match = FindWordsAndGapsRegex ()
			.Matches (line)
			.LastOrDefault (m => m.Index <= position.Offset && position.Offset <= m.Index + m.Length);

		if (match is null)
			return;

		anchor = ToIndex (position.WithOffset (match.Index));
		cursor = anchor + match.Length;
		UpdateTypingFormat ();
	}

	public void SelectLine ()
	{
		TextPosition position = ToPosition (cursor);
		anchor = ToIndex (position.WithOffset (0));
		cursor = anchor + Lines[position.Line].Length;
		UpdateTypingFormat ();
	}

	public void PerformLeft (bool control, bool shift)
	{
		TextPosition position = ToPosition (cursor);

		// Without the Shift key, a selection is left at its beginning.
		if (HasSelection && !shift && !control)
			cursor = SelectionStart;
		else if (position.Offset == 0)
			cursor = Math.Max (cursor - 1, 0);
		else if (control)
			cursor = ToIndex (position.WithOffset (FindPreviousWordOffset (Lines[position.Line], position.Offset)));
		else
			cursor = FindPreviousTextElement (position);

		FinishMovement (shift);
	}

	public void PerformRight (bool control, bool shift)
	{
		TextPosition position = ToPosition (cursor);
		string line = Lines[position.Line];

		if (HasSelection && !shift && !control)
			cursor = SelectionEnd;
		else if (control && position.Offset < line.Length)
			cursor = ToIndex (position.WithOffset (FindNextWordOffset (line, position.Offset)));
		else if (cursor < text.Length)
			cursor = FindNextTextElement (position);

		FinishMovement (shift);
	}

	public void PerformHome (bool control, bool shift)
	{
		cursor = control ? 0 : ToIndex (ToPosition (cursor).WithOffset (0));
		FinishMovement (shift);
	}

	public void PerformEnd (bool control, bool shift)
	{
		TextPosition position = ToPosition (cursor);
		cursor = control ? text.Length : ToIndex (position.WithOffset (Lines[position.Line].Length));
		FinishMovement (shift);
	}

	public void PerformUp (bool shift)
	{
		MoveToAdjacentLine (-1);
		FinishMovement (shift);
	}

	public void PerformDown (bool shift)
	{
		MoveToAdjacentLine (1);
		FinishMovement (shift);
	}

	private void FinishMovement (bool shift)
	{
		if (!shift)
			anchor = cursor;

		UpdateTypingFormat ();
	}

	private void ClearSelection ()
	{
		anchor = cursor;
		UpdateTypingFormat ();
	}

	private void MoveToAdjacentLine (int lineOffset)
	{
		TextPosition position = ToPosition (cursor);
		string[] lines = Lines;
		int newLine = position.Line + lineOffset;

		if (newLine < 0 || newLine >= lines.Length)
			return;

		// Remain at the same text element index (if possible) when changing lines.
		int elementIndex = FindTextElementIndex (lines[position.Line], position.Offset);
		int[] elements = StringInfo.ParseCombiningCharacters (lines[newLine]);

		cursor = ToIndex (new TextPosition (
			line: newLine,
			offset: elementIndex < elements.Length ? elements[elementIndex] : lines[newLine].Length));
	}

	#endregion

	#region Clipboard

	public void PerformCopy (Gdk.Clipboard clipboard)
	{
		// Note we could set the clipboard text to empty if nothing is selected,
		// but this seems to crash on Windows (bug 2070035)
		if (HasSelection)
			clipboard.SetText (SelectedText.ReplaceLineEndings ());
	}

	public void PerformCut (Gdk.Clipboard clipboard)
	{
		PerformCopy (clipboard);
		DeleteSelection ();
	}

	/// <summary>
	/// Pastes text from the clipboard.
	/// </summary>
	public async Task<bool> PerformPaste (Gdk.Clipboard clipboard)
	{
		string? pasted;
		try {
			pasted = await clipboard.ReadTextAsync ();
		} catch (GLib.GException) {
			// The clipboard probably contained an image.
			return false;
		}

		if (string.IsNullOrEmpty (pasted))
			return false;

		InsertText (pasted);

		return true;
	}

	#endregion

	#region Positions

	private TextPosition ToPosition (int index)
	{
		int lineStart = index == 0 ? 0 : text.LastIndexOf (LINE_BREAK, index - 1) + 1;
		return new (
			line: text.AsSpan (0, lineStart).Count (LINE_BREAK),
			offset: index - lineStart);
	}

	private int ToIndex (TextPosition position)
	{
		int index = 0;

		for (int i = 0; i < position.Line; i++)
			index = text.IndexOf (LINE_BREAK, index) + 1;

		return index + position.Offset;
	}

	/// <param name="index">The position in bytes that is used by Pango.</param>
	public TextPosition UTF8IndexToPosition (int index)
	{
		int current = 0;
		int bytes = 0;

		while (bytes < index && current < text.Length) {
			int length = char.IsSurrogatePair (text, current) ? 2 : 1;
			bytes += Encoding.UTF8.GetByteCount (text.AsSpan (current, length));
			current += length;
		}

		return ToPosition (current);
	}

	/// <returns>The position in bytes that is used by Pango.</returns>
	public int PositionToUTF8Index (TextPosition p)
		=> Encoding.UTF8.GetByteCount (text.AsSpan (0, ToIndex (p)));

	/// <summary>
	/// Returns the index of the text element that begins at the specified character.
	/// </summary>
	private static int FindTextElementIndex (string line, int offset)
	{
		int[] elements = StringInfo.ParseCombiningCharacters (line);

		// It's valid to position the caret after the last character in the line.
		int index = Array.FindIndex (elements, i => i >= offset);
		return index < 0 ? elements.Length : index;
	}

	private int FindPreviousTextElement (TextPosition position)
	{
		string line = Lines[position.Line];
		int element = StringInfo.ParseCombiningCharacters (line).Last (i => i < position.Offset);
		return ToIndex (position.WithOffset (element));
	}

	private int FindNextTextElement (TextPosition position)
	{
		string line = Lines[position.Line];

		// The line break is the only element after the end of the line.
		return position.Offset == line.Length
			? cursor + 1
			: cursor + StringInfo.GetNextTextElementLength (line, position.Offset);
	}

	private static int FindPreviousWordOffset (string line, int offset)
		=> FindWords (line).LastOrDefault (i => i < offset, 0);

	private static int FindNextWordOffset (string line, int offset)
		=> FindWords (line).FirstOrDefault (i => i > offset, line.Length);

	/// <summary>
	/// Returns the index of the first character of each word in the line.
	/// </summary>
	private static IEnumerable<int> FindWords (string s)
		=> FindWordsRegex ().Matches (s).Select (m => m.Index);

	[GeneratedRegex (@"\b\w")] private static partial Regex FindWordsRegex ();

	[GeneratedRegex (@"\w+|\W+")] private static partial Regex FindWordsAndGapsRegex ();

	#endregion
}
