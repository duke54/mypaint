using System;
using System.Linq;
using Cairo;
using Pinta.Core;

namespace Pinta.Tools;

public enum TextStyle
{
	Normal,
	NormalAndOutline,
	Outline,
	FillBackground,
}

/// <summary>
/// Describes everything that determines the appearance of a text on the canvas.
/// </summary>
internal sealed record TextDrawing : ILayerObject
{
	private const int MAXIMUM_NAME_LENGTH = 24;

	public required TextContent Content { get; init; }

	/// <summary>
	/// The upper end of the first line at its left end, center, or right end, depending on the alignment.
	/// </summary>
	public required PointI Position { get; init; }

	public required TextAlignment Alignment { get; init; }
	public required TextStyle Style { get; init; }
	public required int OutlineWidth { get; init; }

	/// <summary>
	/// The color of the outline or of the background. The color of the characters is a part of their format.
	/// </summary>
	public required Color SecondaryColor { get; init; }

	public required HatchPattern? FillPattern { get; init; }
	public required bool UseAntialiasing { get; init; }
	public required BlendMode? BlendMode { get; init; }
	public required DocumentSelection? Clip { get; init; }

	public bool HasOutline => Style is TextStyle.NormalAndOutline or TextStyle.Outline;

	/// <summary>
	/// The beginning of the text.
	/// </summary>
	public string LayerName {
		get {
			string text = string.Join (' ', Content.Text.Split ((char[]?) null, StringSplitOptions.RemoveEmptyEntries));

			if (text.Length == 0)
				return Translations.GetString ("Text");

			if (text.Length <= MAXIMUM_NAME_LENGTH)
				return text;

			// A character can consist of two parts, which must not be separated.
			int length = char.IsHighSurrogate (text[MAXIMUM_NAME_LENGTH - 1]) ? MAXIMUM_NAME_LENGTH - 1 : MAXIMUM_NAME_LENGTH;
			return text[..length].TrimEnd () + "…";
		}
	}

	/// <param name="emptyFormat">The format for the height of the last line if it is empty.</param>
	public TextLayout CreateLayout (TextFormat? emptyFormat = null)
		=> new (Content, emptyFormat ?? Content.Runs.LastOrDefault ()?.Format ?? TextFormat.Default, Alignment, UseAntialiasing);

	public LayerObjectImage CreateImage ()
	{
		TextLayout layout = CreateLayout ();
		int margin = 2 + (HasOutline ? (int) Math.Ceiling (OutlineWidth / 2.0 * MITER_LIMIT) : 0);
		RectangleI area = layout.DrawnBounds;
		return new (
			new RectangleI (area.X + Position.X, area.Y + Position.Y, area.Width, area.Height).Inflated (margin, margin),
			g => Draw (g, layout));
	}

	/// <summary>
	/// How far the outline of a pointed corner can reach, as a multiple of the usual distance.
	/// </summary>
	private const double MITER_LIMIT = 4;

	private void Draw (Context g, TextLayout layout)
	{
		g.Save ();

		// This only has an effect on the outline and the background.
		g.Antialias = UseAntialiasing ? Antialias.Gray : Antialias.None;

		if (Style == TextStyle.FillBackground) {
			RectangleI area = layout.Bounds;
			g.FillRectangle (new RectangleD (area.X + Position.X, area.Y + Position.Y, area.Width, area.Height), SecondaryColor);
		}

		g.LineWidth = OutlineWidth;
		g.MiterLimit = MITER_LIMIT;

		if (Style == TextStyle.Outline)
			layout.Stroke (g, Position, color => new ToolFill (color, SecondaryColor, FillPattern));
		else if (Style == TextStyle.NormalAndOutline)
			layout.Stroke (g, Position, color => FillPattern is null ? SecondaryColor : new ToolFill (SecondaryColor, color, FillPattern));

		if (Style != TextStyle.Outline)
			layout.Fill (g, Position, SecondaryColor, FillPattern);

		g.Restore ();
	}
}
