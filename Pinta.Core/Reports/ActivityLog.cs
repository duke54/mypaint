using System;
using System.Collections.Generic;
using System.Linq;

namespace Pinta.Core;

/// <summary>
/// Remembers the last actions of the user until the application is closed. They are a part of bug reports,
/// where they help to repeat the steps before an error. Names of files are not included.
/// </summary>
public static class ActivityLog
{
	private const int MAXIMUM_ENTRIES = 40;

	private sealed record Entry (DateTime Time, string Text)
	{
		public int Count { get; set; } = 1;
	}

	private static readonly object sync = new ();
	private static readonly LinkedList<Entry> entries = [];

	/// <summary>
	/// The complete description of the last error, or null if there wasn't any.
	/// </summary>
	public static string? LastError { get; private set; }

	public static void Add (string text)
	{
		// The labels of menu items contain the letter for the keyboard.
		text = text.Replace ("_", string.Empty).Trim ();

		if (text.Length == 0)
			return;

		lock (sync) {

			if (entries.Last?.Value is Entry last && last.Text == text) {
				last.Count++;
				return;
			}

			entries.AddLast (new Entry (DateTime.Now, text));

			if (entries.Count > MAXIMUM_ENTRIES)
				entries.RemoveFirst ();
		}
	}

	public static void AddError (string message, string details)
	{
		LastError = string.IsNullOrWhiteSpace (details) ? message : $"{message}\n{details}";
		Add ($"Error: {message}");
	}

	/// <returns>A line for each action, from the first to the last one</returns>
	public static string GetText ()
	{
		lock (sync)
			return string.Join ('\n', entries.Select (entry =>
				$"{entry.Time:HH:mm:ss} {entry.Text}" + (entry.Count > 1 ? $" ({entry.Count} times)" : string.Empty)));
	}
}
