using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Helps effects that draw shapes or text on the image.
/// </summary>
internal static class CairoDrawing
{
	/// <summary>
	/// Copies the source, and draws on top of it. Nothing outside of the area is changed.
	/// </summary>
	/// <param name="keepImage">If this is false, the drawing is on a transparent background.</param>
	public static void Render (ImageSurface source, ImageSurface destination, RectangleI area, bool keepImage, Action<Context> draw)
	{
		using Context g = new (destination);
		g.Rectangle (area.X, area.Y, area.Width, area.Height);
		g.Clip ();

		if (keepImage) {
			source.CopyArea (destination, area);
			destination.MarkDirty ();
		} else {
			g.Operator = Operator.Clear;
			g.Paint ();
			g.Operator = Operator.Over;
		}

		draw (g);
		destination.Flush ();
	}

	/// <param name="size">The height of the font in pixels</param>
	public static Pango.Layout CreateLayout (Context g, string text, string font, double size, bool isBold = false, bool isItalic = false)
	{
		Pango.FontDescription description = Pango.FontDescription.FromString (font);
		description.SetAbsoluteSize (Pango.Functions.UnitsFromDouble (Math.Max (1, size)));
		if (isBold)
			description.SetWeight (Pango.Weight.Bold);
		if (isItalic)
			description.SetStyle (Pango.Style.Italic);

		// Subpixel rendering is only suitable for text on the screen, because it draws colored edges.
		using FontOptions options = new () {
			Antialias = Antialias.Gray,
			HintStyle = HintStyle.Slight,
			HintMetrics = HintMetrics.Off,
		};

		Pango.Layout layout = PangoCairo.Functions.CreateLayout (g);
		Pango.Context context = layout.GetContext ();
		PangoCairo.Functions.ContextSetFontOptions (context, options);
		context.SetRoundGlyphPositions (false);
		layout.ContextChanged ();
		layout.SetFontDescription (description);
		layout.SetText (text, -1);
		return layout;
	}

	/// <summary>
	/// Draws a text, whose position is given by a point of its area.
	/// </summary>
	/// <param name="alignment">(0, 0) for the top left corner, (0.5, 0.5) for the center, and (1, 1) for the bottom right corner</param>
	public static void DrawText (Context g, Pango.Layout layout, PointD position, PointD alignment, Color color)
	{
		layout.GetPixelSize (out int width, out int height);
		g.MoveTo (position.X - alignment.X * width, position.Y - alignment.Y * height);
		g.SetSourceColor (color);
		PangoCairo.Functions.ShowLayout (g, layout);
	}
}
