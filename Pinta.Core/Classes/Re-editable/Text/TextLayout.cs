// 
// TextLayout.cs
//  
// Author:
//       Cameron White <cameronwhite91@gmail.com>
// 
// Copyright (c) 2015 Cameron White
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
using System.Globalization;
using System.Linq;
using System.Security;
using System.Text;
using Cairo;

namespace Pinta.Core;

/// <summary>
/// Calculates the positions of the characters of a text, and draws them.
///
/// All positions are relative to the anchor of the text. Depending on the alignment, this is the left end,
/// the center, or the right end of the first line.
/// </summary>
public sealed class TextLayout
{
	/// <summary>
	/// The size of a text must not depend on the screen, because the text is a part of the image.
	/// </summary>
	private const double RESOLUTION = 96;

	private static readonly Dictionary<TextFormat, string> markup_cache = [];

	private readonly TextContent content;
	private readonly Pango.Layout layout;
	private readonly PointI offset;

	/// <param name="emptyFormat">Determines the height of the cursor if the text or its last line is empty.</param>
	public TextLayout (TextContent content, TextFormat emptyFormat, TextAlignment alignment, bool useAntialiasing)
	{
		this.content = content;

		layout = Pango.Layout.New (CreateContext (useAntialiasing));

		layout.SetFontDescription (emptyFormat.CreateFontDescription ());

		layout.SetAlignment (alignment switch {
			TextAlignment.Right => Pango.Alignment.Right,
			TextAlignment.Center => Pango.Alignment.Center,
			_ => Pango.Alignment.Left,
		});

		SetColors (_ => null);

		layout.GetPixelExtents (out RectangleI ink, out RectangleI logical);

		offset = alignment switch {
			TextAlignment.Right => new (-logical.Width, 0),
			TextAlignment.Center => new (-logical.Width / 2, 0),
			_ => PointI.Zero,
		};

		Bounds = Move (logical);
		DrawnBounds = Move (ink.IsEmpty ? logical : ink.Union (logical));
	}

	private static Pango.Context CreateContext (bool useAntialiasing)
	{
		using FontOptions options = new () {
			Antialias = useAntialiasing ? Antialias.Gray : Antialias.None,
			HintStyle = useAntialiasing ? HintStyle.Slight : HintStyle.Full,
			HintMetrics = useAntialiasing ? HintMetrics.Off : HintMetrics.On,
		};

		Pango.Context context = PangoCairo.Functions.FontMapGetDefault ().CreateContext ();
		PangoCairo.Functions.ContextSetResolution (context, RESOLUTION);
		PangoCairo.Functions.ContextSetFontOptions (context, options);
		context.SetRoundGlyphPositions (!useAntialiasing);
		return context;
	}

	/// <summary>
	/// The area of the lines. This doesn't include parts of characters that reach into the neighboring area.
	/// </summary>
	public RectangleI Bounds { get; }

	/// <summary>
	/// The area that contains all pixels of the text.
	/// </summary>
	public RectangleI DrawnBounds { get; }

	#region Positions

	/// <param name="index">The position in bytes. See <see cref="TextEngine.PositionToUTF8Index"/>.</param>
	public RectangleI GetCursorRectangle (int index)
	{
		layout.GetCursorPos (index, out RectangleI strong, out _);
		return Move (ToPixels (strong));
	}

	/// <summary>
	/// Calculates the area of a part of a line.
	/// </summary>
	/// <param name="start">The position in bytes.</param>
	/// <param name="end">The position in bytes. It has to be in the same line.</param>
	public RectangleI GetRangeRectangle (int start, int end)
	{
		layout.IndexToPos (start, out RectangleI first);
		layout.IndexToPos (end, out RectangleI last);

		int left = Math.Min (first.X, last.X);
		int right = Math.Max (first.X, last.X);

		return Move (ToPixels (new RectangleI (left, first.Y, right - left, first.Height)));
	}

	/// <returns>The position in bytes of the character that is next to the point.</returns>
	public int PointToIndex (PointI point)
	{
		int x = PangoExtensions.UnitsFromPixels (point.X - offset.X);
		int y = PangoExtensions.UnitsFromPixels (point.Y - offset.Y);

		layout.XyToIndex (x, y, out int index, out int trailing);

		if (trailing == 0)
			return index;

		// The number of trailing characters isn't the number of bytes.
		byte[] bytes = Encoding.UTF8.GetBytes (content.Text);
		string rest = Encoding.UTF8.GetString (bytes, index, bytes.Length - index);
		return index + rest.EnumerateRunes ().Take (trailing).Sum (rune => rune.Utf8SequenceLength);
	}

	private RectangleI Move (RectangleI area)
		=> area with { X = area.X + offset.X, Y = area.Y + offset.Y };

	private static RectangleI ToPixels (RectangleI area)
	{
		int left = PangoExtensions.UnitsToPixels (area.X);
		int top = PangoExtensions.UnitsToPixels (area.Y);
		int right = PangoExtensions.UnitsToPixels (area.X + area.Width);
		int bottom = PangoExtensions.UnitsToPixels (area.Y + area.Height);
		return new (left, top, right - left, bottom - top);
	}

	#endregion

	#region Drawing

	/// <summary>
	/// Draws the area of the text with the color of each part.
	/// </summary>
	/// <param name="patternBackground">The second color, if there is a pattern.</param>
	public void Fill (Context g, PointI position, Color patternBackground, HatchPattern? pattern)
	{
		ImmutableArray<Color> colors = GetColors ();

		if (pattern is null && colors.Length > 1) {
			SetColors (format => GetColorMarkup (format.Color));
			ShowLayout (g, position);
			return;
		}

		foreach (Color color in colors) {

			// A pattern can't be a part of the layout, so the text is drawn once for each color.
			if (colors.Length > 1)
				SetColors (format => format.Color == color ? null : INVISIBLE);

			new ToolFill (color, patternBackground, pattern).SetAsSource (g);
			ShowLayout (g, position);
		}
	}

	/// <summary>
	/// Draws the outline of the text.
	/// </summary>
	/// <param name="getFill">Returns the color of the outline for the color of a part.</param>
	public void Stroke (Context g, PointI position, Func<Color, ToolFill> getFill)
	{
		ImmutableArray<IGrouping<ToolFill, Color>> groups = [.. GetColors ().GroupBy (getFill)];

		foreach (IGrouping<ToolFill, Color> group in groups) {

			g.Save ();

			// The path of the layout can't be divided, so the other parts are removed by a clip region.
			if (groups.Length > 1)
				ClipToColors (g, position, [.. group]);

			g.MoveTo (position.X + offset.X, position.Y + offset.Y);
			PangoCairo.Functions.LayoutPath (g, layout);
			group.Key.SetAsSource (g);
			g.Stroke ();

			g.Restore ();
		}
	}

	/// <summary>
	/// The colors of the parts, in the order of the text.
	/// </summary>
	private ImmutableArray<Color> GetColors ()
		=> [.. content.Runs.Select (run => run.Format.Color).Distinct ()];

	private void ShowLayout (Context g, PointI position)
	{
		g.MoveTo (position.X + offset.X, position.Y + offset.Y);
		PangoCairo.Functions.ShowLayout (g, layout);
	}

	private void ClipToColors (Context g, PointI position, ImmutableArray<Color> colors)
	{
		int index = 0;
		bool isLineStart = true;

		foreach (TextRun run in content.Runs) {

			string[] parts = run.Text.Split ('\n');

			for (int i = 0; i < parts.Length; i++) {

				if (i > 0) {
					index++;
					isLineStart = true;
				}

				int end = index + Encoding.UTF8.GetByteCount (parts[i]);

				if (end > index && colors.Contains (run.Format.Color)) {

					RectangleI area = GetRangeRectangle (index, end);
					bool isLineEnd = i + 1 < parts.Length || end == Encoding.UTF8.GetByteCount (content.Text);

					// The outline can be wider than the line.
					int left = isLineStart ? DrawnBounds.X - area.Height : area.X;
					int right = isLineEnd ? DrawnBounds.X + DrawnBounds.Width + area.Height : area.X + area.Width;

					g.Rectangle (position.X + left, position.Y + area.Y, right - left, area.Height);
				}

				isLineStart &= end == index;
				index = end;
			}
		}

		g.Clip ();
	}

	#endregion

	#region Markup

	/// <summary>
	/// The value 0 would mean that there is no transparency. This value has no visible effect with 8 bits.
	/// </summary>
	private const string INVISIBLE = "alpha=\"1\"";

	/// <param name="getColorMarkup">Returns the attributes for the color, or null for the color of the context.</param>
	private void SetColors (Func<TextFormat, string?> getColorMarkup)
	{
		StringBuilder markup = new ();

		foreach (TextRun run in content.Runs) {
			markup.Append ("<span ");
			markup.Append (GetFontMarkup (run.Format));
			markup.Append (getColorMarkup (run.Format));
			markup.Append ('>');
			markup.Append (SecurityElement.Escape (run.Text));
			markup.Append ("</span>");
		}

		layout.SetMarkup (markup.ToString (), -1);
	}

	private static string GetFontMarkup (TextFormat format)
	{
		TextFormat key = format with { Color = default };

		if (markup_cache.TryGetValue (key, out string? cached))
			return cached;

		string font = SecurityElement.Escape (format.CreateFontDescription ().ToString ())!;

		string result = $"font_desc=\"{font}\" ";

		if (format.IsUnderlined)
			result += "underline=\"single\" ";

		if (format.IsStruckThrough)
			result += "strikethrough=\"true\" ";

		markup_cache.Add (key, result);
		return result;
	}

	private static string GetColorMarkup (Color color)
	{
		static int ToByte (double value) => (int) Math.Round (Math.Clamp (value, 0, 1) * 255);

		int alpha = Math.Max (1, (int) Math.Round (color.A * 65535));

		return string.Create (
			CultureInfo.InvariantCulture,
			$"color=\"#{ToByte (color.R):x2}{ToByte (color.G):x2}{ToByte (color.B):x2}\" alpha=\"{alpha}\"");
	}

	#endregion
}
