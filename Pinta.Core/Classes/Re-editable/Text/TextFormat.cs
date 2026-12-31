using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Cairo;

namespace Pinta.Core;

/// <summary>
/// The appearance of a character.
/// </summary>
public sealed record TextFormat
{
	/// <summary>
	/// The name of the font in the notation of <see cref="Pango.FontDescription"/>, without its size.
	/// Apart from the font family, it can contain a style, for example "Noto Sans Light".
	/// </summary>
	public required string FontName { get; init; }

	/// <summary>
	/// The size in points.
	/// </summary>
	public required double FontSize { get; init; }

	public bool IsBold { get; init; }
	public bool IsItalic { get; init; }
	public bool IsUnderlined { get; init; }
	public bool IsStruckThrough { get; init; }
	public Color Color { get; init; } = Color.Black;

	public static TextFormat Default { get; } = new () { FontName = "Sans", FontSize = 12 };

	/// <summary>
	/// Reads a font with its size from the notation of <see cref="Pango.FontDescription"/>.
	/// </summary>
	public static TextFormat FromFontDescription (string text)
	{
		Pango.FontDescription description = Pango.FontDescription.FromString (text);
		int size = description.GetSize ();

		description.UnsetFields (Pango.FontMask.Size);

		return Default with {
			FontName = description.ToString () is { Length: > 0 } name ? name : Default.FontName,
			FontSize = size > 0 ? Pango.Functions.UnitsToDouble (size) : Default.FontSize,
		};
	}

	public Pango.FontDescription CreateFontDescription ()
	{
		Pango.FontDescription result = Pango.FontDescription.FromString (FontName);
		result.SetSize (Pango.Functions.UnitsFromDouble (FontSize));

		if (IsBold)
			result.SetWeight (Pango.Weight.Bold);

		if (IsItalic)
			result.SetStyle (Pango.Style.Italic);

		return result;
	}
}

/// <summary>
/// A part of a text with a uniform format. Lines are separated by "\n".
/// </summary>
public sealed record TextRun (string Text, TextFormat Format);

/// <summary>
/// A text with its formats. It can't be changed, so it is suitable for the history.
/// </summary>
public sealed class TextContent : IEquatable<TextContent>
{
	/// <param name="runs">Neighboring runs must have different formats.</param>
	private TextContent (ImmutableArray<TextRun> runs)
	{
		Runs = runs;
		Text = string.Concat (runs.Select (run => run.Text));
	}

	public static TextContent Empty { get; } = new ([]);

	public ImmutableArray<TextRun> Runs { get; }

	public string Text { get; }

	public bool IsEmpty => Text.Length == 0;

	public static TextContent Create (IEnumerable<TextRun> runs)
	{
		ImmutableArray<TextRun>.Builder result = ImmutableArray.CreateBuilder<TextRun> ();

		foreach (TextRun run in runs) {
			if (run.Text.Length == 0)
				continue;

			if (result.Count > 0 && result[^1].Format == run.Format)
				result[^1] = run with { Text = result[^1].Text + run.Text };
			else
				result.Add (run);
		}

		return new (result.ToImmutable ());
	}

	/// <param name="formats">The format of each character.</param>
	public static TextContent Create (string text, IReadOnlyList<TextFormat> formats)
	{
		List<TextRun> runs = [];
		StringBuilder current = new ();

		for (int i = 0; i < text.Length; i++) {
			current.Append (text[i]);

			if (i + 1 == text.Length || formats[i + 1] != formats[i]) {
				runs.Add (new TextRun (current.ToString (), formats[i]));
				current.Clear ();
			}
		}

		return Create (runs);
	}

	public bool Equals (TextContent? other)
		=> other is not null && Runs.SequenceEqual (other.Runs);

	public override bool Equals (object? obj)
		=> Equals (obj as TextContent);

	public override int GetHashCode ()
		=> Text.GetHashCode ();

	public override string ToString ()
		=> Text;
}
