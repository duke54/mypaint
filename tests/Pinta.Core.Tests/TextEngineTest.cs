using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class TextEngineTest
{
	// The string below contains combining characters, so there are fewer text elements than chars.
	private readonly IReadOnlyList<string> test_snippet = [
		"a\u0304\u0308bc\u0327",
		"c\u0327ba\u0304\u0308",
		"bc\u0327a\u0304\u0308"
	];

	private static string LinesToString (string[] lines) => string.Join (Environment.NewLine, lines);

	[OneTimeSetUp]
	public void Init ()
	{
		Pango.Module.Initialize ();
	}

	[Test]
	public void PerformEnter ()
	{
		TextEngine engine = new (["foo", "bar"]);
		engine.SetCursorPosition (new TextPosition (1, 1), true);
		engine.PerformEnter ();

		Assert.That (engine.LineCount, Is.EqualTo (3));
		Assert.That (engine.ToString (), Is.EqualTo (LinesToString (["foo", "b", "ar"])));
		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (2, 0)));
	}

	[Test]
	public void DeleteMultiLineSelection ()
	{
		TextEngine engine = new (["line 1", "line 2", "line 3"]);
		engine.SetCursorPosition (new TextPosition (0, 2), true);
		engine.PerformDown (true);
		engine.PerformDown (true);
		engine.PerformDelete ();

		Assert.That (engine.LineCount, Is.EqualTo (1));
		Assert.That (engine.ToString (), Is.EqualTo (LinesToString (["line 3"])));
	}

	[Test]
	public void DeleteSelection ()
	{
		TextEngine engine = new (["это тест", "это еще один тест"]);
		engine.SetCursorPosition (new TextPosition (0, 2), true);
		engine.PerformDown (true);
		engine.PerformDelete ();

		Assert.That (engine.LineCount, Is.EqualTo (1));
		Assert.That (engine.ToString (), Is.EqualTo (LinesToString (["это еще один тест"])));
		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (0, 2)));
	}

	[Test]
	public void BackspaceJoinLines ()
	{
		TextEngine engine = new (["foo", "bar"]);
		engine.SetCursorPosition (new TextPosition (1, 0), true);
		engine.PerformBackspace (false);

		Assert.That (engine.LineCount, Is.EqualTo (1));
		Assert.That (engine.ToString (), Is.EqualTo ("foobar"));
		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (0, 3)));
	}

	[Test]
	public void Backspace ()
	{
		TextEngine engine = new (test_snippet);

		// End of a line.
		engine.SetCursorPosition (new TextPosition (0, 6), true);
		engine.PerformBackspace (false);

		Assert.That (engine.Lines[0], Is.EqualTo ("a\u0304\u0308b"));
		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (0, 4)));

		// First character of a line.
		engine.SetCursorPosition (new TextPosition (1, 2), true);
		engine.PerformBackspace (false);

		Assert.That (engine.Lines[1], Is.EqualTo ("ba\u0304\u0308"));
		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (1, 0)));

		// Middle of a line.
		engine.SetCursorPosition (new TextPosition (2, 3), true);
		engine.PerformBackspace (false);

		Assert.That (engine.Lines[2], Is.EqualTo ("ba\u0304\u0308"));
		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (2, 1)));
	}

	[Test]
	public void ControlBackspace ()
	{
		TextEngine engine = new ([string.Join ("  ", test_snippet)]);

		engine.SetCursorPosition (new TextPosition (0, 19), true);
		engine.PerformBackspace (true);

		Assert.That (engine.Lines[0], Is.EqualTo ("a\u0304\u0308bc\u0327  c\u0327ba\u0304\u0308  a\u0304\u0308"));
		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (0, 16)));

		engine.PerformBackspace (true);

		Assert.That (engine.Lines[0], Is.EqualTo ("a\u0304\u0308bc\u0327  a\u0304\u0308"));
		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (0, 8)));

		engine.PerformBackspace (true);

		Assert.That (engine.Lines[0], Is.EqualTo ("a\u0304\u0308"));
		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (0, 0)));

		engine.PerformBackspace (true);

		Assert.That (engine.Lines[0], Is.EqualTo ("a\u0304\u0308"));
		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (0, 0)));
	}

	[Test]
	public void DeleteJoinLines ()
	{
		TextEngine engine = new (["foo", "bar"]);
		engine.SetCursorPosition (new TextPosition (0, 3), true);
		engine.PerformDelete ();

		Assert.That (engine.LineCount, Is.EqualTo (1));
		Assert.That (engine.ToString (), Is.EqualTo ("foobar"));
		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (0, 3)));

		// Nothing happens when deleting at the end of the last line.
		engine.SetCursorPosition (new TextPosition (0, 6), true);
		engine.PerformDelete ();

		Assert.That (engine.LineCount, Is.EqualTo (1));
		Assert.That (engine.ToString (), Is.EqualTo ("foobar"));
		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (0, 6)));
	}

	[Test]
	public void Delete ()
	{
		TextEngine engine = new (test_snippet);

		// Beginning of a line.
		engine.SetCursorPosition (new TextPosition (0, 0), true);
		engine.PerformDelete ();

		Assert.That (engine.Lines[0], Is.EqualTo ("bc\u0327"));
		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (0, 0)));

		// Middle of a line.
		engine.SetCursorPosition (new TextPosition (2, 1), true);
		engine.PerformDelete ();

		Assert.That (engine.Lines[2], Is.EqualTo ("ba\u0304\u0308"));
		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (2, 1)));

		// End of a line.
		engine.SetCursorPosition (new TextPosition (1, 3), true);
		engine.PerformDelete ();

		Assert.That (engine.Lines[1], Is.EqualTo ("c\u0327b"));
		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (1, 3)));
	}

	[Test]
	public void PerformLeftRight ()
	{
		TextEngine engine = new (test_snippet.Append ("a longer line"));

		engine.SetCursorPosition (new TextPosition (0, 3), true);
		engine.PerformRight (false, false);

		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (0, 4)));

		engine.PerformRight (false, false);

		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (0, 6)));

		engine.PerformRight (false, false);
		engine.PerformRight (false, false);

		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (1, 2)));

		engine.PerformLeft (false, false);

		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (1, 0)));

		engine.PerformLeft (false, false);

		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (0, 6)));

		// Test bug #1824, when going from a longer line up to a shorter line
		engine.SetCursorPosition (new TextPosition (3, 0), true); ;
		engine.PerformLeft (false, false);
		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (2, 6)));

		// Should stay at the beginning / end when attempting to advance further.
		engine.SetCursorPosition (new TextPosition (0, 0), true);
		engine.PerformLeft (false, false);

		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (0, 0)));

		TextPosition endPosition = new (engine.LineCount - 1, engine.Lines.Last ().Length);
		engine.SetCursorPosition (endPosition, true);
		engine.PerformRight (false, false);

		Assert.That (engine.CurrentPosition, Is.EqualTo (endPosition));
	}

	[Test]
	public void PerformControlLeftRight ()
	{
		TextEngine engine = new ([string.Join ("  ", test_snippet)]);

		engine.SetCursorPosition (new TextPosition (0, 0), true);
		engine.PerformRight (true, false);

		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (0, 8)));

		engine.SetCursorPosition (new TextPosition (0, 7), true);
		engine.PerformRight (true, false);

		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (0, 8)));

		engine.PerformRight (true, false);
		engine.PerformRight (true, false);

		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (0, 22)));

		engine.PerformLeft (true, false);
		engine.PerformLeft (true, false);

		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (0, 8)));

		engine.PerformLeft (true, false);

		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (0, 0)));
	}

	[Test]
	public void PerformUpDown ()
	{
		TextEngine engine = new (test_snippet);

		engine.SetCursorPosition (new TextPosition (1, 2), true);
		engine.PerformUp (false);
		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (0, 3)));

		engine.PerformDown (false);
		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (1, 2)));
	}

	private static TextFormat CreateFormat (double size) => TextFormat.Default with { FontSize = size };

	private static TextEngine CreateEngine (string text)
	{
		TextEngine engine = new ();
		engine.SetContent (TextContent.Empty, CreateFormat (10));
		engine.InsertText (text);
		return engine;
	}

	private static void AssertRuns (TextEngine engine, params (string Text, double Size)[] expected)
		=> Assert.That (engine.Content.Runs.Select (run => (run.Text, run.Format.FontSize)), Is.EqualTo (expected));

	[Test]
	public void ChangeFormatOfSelection ()
	{
		TextEngine engine = CreateEngine ("one two\nthree");
		engine.SetCursorPosition (new TextPosition (0, 5), true);
		engine.SelectWord ();
		Assert.That (engine.SelectedText, Is.EqualTo ("two"));

		engine.ChangeFormat (format => format with { FontSize = 20 });
		AssertRuns (engine, ("one ", 10), ("two", 20), ("\nthree", 10));

		// The selection remains, so the format can be changed again.
		engine.ChangeFormat (format => format with { FontSize = 30 });
		AssertRuns (engine, ("one ", 10), ("two", 30), ("\nthree", 10));
	}

	[Test]
	public void ChangeFormatWithoutSelection ()
	{
		TextEngine engine = CreateEngine ("one two");
		engine.SelectWord ();
		engine.ChangeFormat (format => format with { FontSize = 20 });
		engine.PerformEnd (false, false);

		// Only the changed property is replaced in the whole text.
		engine.ChangeFormat (format => format with { IsBold = true });

		AssertRuns (engine, ("one ", 10), ("two", 20));
		Assert.That (engine.Content.Runs.All (run => run.Format.IsBold), Is.True);
	}

	[Test]
	public void TypedTextUsesTheFormatAtTheCursor ()
	{
		TextEngine engine = CreateEngine ("one two");
		engine.SelectWord ();
		engine.ChangeFormat (format => format with { FontSize = 20 });

		engine.PerformEnd (false, false);
		engine.InsertText ("X");
		AssertRuns (engine, ("one ", 10), ("twoX", 20));

		engine.PerformHome (false, false);
		engine.InsertText ("Y");
		AssertRuns (engine, ("Yone ", 10), ("twoX", 20));

		// The replacement of a selected text keeps its format.
		engine.PerformEnd (false, false);
		engine.SelectWord ();
		engine.InsertText ("Z");
		AssertRuns (engine, ("Yone ", 10), ("Z", 20));
	}

	[Test]
	public void EmptyTextKeepsTheFormat ()
	{
		TextEngine engine = CreateEngine ("one");
		engine.ChangeFormat (format => format with { FontSize = 20 });
		engine.SelectAll ();
		engine.PerformDelete ();
		Assert.That (engine.IsEmpty, Is.True);

		engine.InsertText ("two");
		AssertRuns (engine, ("two", 20));
	}

	[Test]
	public void InsertSeveralLines ()
	{
		TextEngine engine = CreateEngine ("ab");
		engine.PerformLeft (false, false);
		engine.InsertText ("1\r\n\r\n2");

		Assert.That (engine.Lines, Is.EqualTo (new[] { "a1", "", "2b" }));
		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (2, 1)));
	}

	[Test]
	public void ReplacedContentMovesTheCursor ()
	{
		TextEngine engine = CreateEngine ("one two three");
		TextContent before = engine.Content;

		engine.SetCursorPosition (new TextPosition (0, 7), true);
		engine.PerformBackspace (false);
		engine.PerformBackspace (false);
		engine.PerformEnd (false, false);

		engine.SetContent (before, CreateFormat (10));

		Assert.That (engine.ToString (), Is.EqualTo ("one two three"));
		Assert.That (engine.CurrentPosition, Is.EqualTo (new TextPosition (0, 7)));
	}

	[Test]
	public void BytePositions ()
	{
		TextEngine engine = CreateEngine ("aé😀\nb");

		foreach ((TextPosition position, int index) in new[] {
			(new TextPosition (0, 0), 0),
			(new TextPosition (0, 1), 1),
			(new TextPosition (0, 2), 3),
			(new TextPosition (0, 4), 7),
			(new TextPosition (1, 0), 8),
			(new TextPosition (1, 1), 9),
		}) {
			Assert.That (engine.PositionToUTF8Index (position), Is.EqualTo (index));
			Assert.That (engine.UTF8IndexToPosition (index), Is.EqualTo (position));
		}
	}

	[Test]
	public void CloneIsIndependent ()
	{
		TextEngine engine = CreateEngine ("one two");
		engine.SelectWord ();

		TextEngine clone = engine.Clone ();
		Assert.That (clone.SelectedText, Is.EqualTo ("two"));

		clone.InsertText ("X");
		clone.ChangeFormat (format => format with { FontSize = 20 });

		Assert.That (engine.ToString (), Is.EqualTo ("one two"));
		AssertRuns (engine, ("one two", 10));
	}
}
