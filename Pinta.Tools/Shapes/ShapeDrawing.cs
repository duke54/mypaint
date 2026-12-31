using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Tools;

public enum ShapeFillStyle
{
	Outline,
	Fill,
	FillAndOutline,
}

/// <summary>
/// Describes everything that determines the appearance of a shape on the canvas.
/// </summary>
internal sealed record ShapeDrawing : ILayerObject<ShapeDrawing>
{
	public const int MAXIMUM_LINE_WIDTH = 2000;
	public const int MAXIMUM_CORNER_SIZE = 2000;

	public static string Kind => "shape";

	public required ShapeDefinition Shape { get; init; }
	public required ShapeBox Box { get; init; }
	public required ShapeFillStyle Style { get; init; }
	public required Color OutlineColor { get; init; }

	/// <summary>
	/// The color of the area, if the shape also has an outline.
	/// A shape without an outline is filled with the outline color instead.
	/// </summary>
	public required Color FillColor { get; init; }

	/// <summary>
	/// The pattern for the outline and the area, or null if they have a single color. It consists of both colors.
	/// </summary>
	public required HatchPattern? FillPattern { get; init; }

	/// <summary>
	/// Whether the secondary color of the palette is used for the outline, and the primary color for the area.
	/// </summary>
	public required bool HasSwappedColors { get; init; }
	public required int LineWidth { get; init; }
	public required string DashPattern { get; init; }
	public required int CornerSize { get; init; }
	public required bool UseAntialiasing { get; init; }

	public required BlendMode? BlendMode { get; init; }
	public required DocumentSelection? Clip { get; init; }

	public string LayerName => Shape.Name;

	private bool HasOutline => Style != ShapeFillStyle.Fill;

	public bool IsValid ()
	{
		const double MAXIMUM_COORDINATE = 1_000_000;

		return
			LineWidth is >= 1 and <= MAXIMUM_LINE_WIDTH
			&& CornerSize is >= 0 and <= MAXIMUM_CORNER_SIZE
			&& Math.Abs (Box.Center.X) < MAXIMUM_COORDINATE
			&& Math.Abs (Box.Center.Y) < MAXIMUM_COORDINATE
			&& Math.Abs (Box.Width) < MAXIMUM_COORDINATE
			&& Math.Abs (Box.Height) < MAXIMUM_COORDINATE;
	}

	public ShapeDrawing Place (PointI offset, BlendMode blendMode)
		=> this with {
			Box = Box with { Center = Box.Center + (PointD) offset },
			Clip = Clip?.Move (offset),
			BlendMode = (BlendMode ?? Core.BlendMode.Normal) == blendMode ? BlendMode : blendMode,
		};

	public ShapeDrawing MakeOpaque ()
		=> this with {
			OutlineColor = OutlineColor with { A = 1 },
			FillColor = FillColor with { A = 1 },
		};

	/// <summary>
	/// Whether a point is within the shape, also if the shape isn't filled.
	/// </summary>
	public bool Contains (PointD point)
	{
		ShapePath path = CreatePath ();

		using Context g = CairoExtensions.CreatePathContext ();
		g.FillRule = path.FillRule;
		path.AppendTo (g, filledPartsOnly: true);
		return g.InFill (point.X, point.Y);
	}

	/// <summary>
	/// Calculates the outline with the coordinates of the canvas.
	/// </summary>
	private ShapePath CreatePath ()
	{
		double width = Math.Abs (Box.Width);
		double height = Math.Abs (Box.Height);
		double scaleX = Box.Width < 0 ? -1 : 1;
		double scaleY = Box.Height < 0 ? -1 : 1;

		// A line with an odd width is only sharp if it goes through the middle of the pixels.
		double offset = HasOutline && LineWidth % 2 == 1 ? 0.5 : 0;

		ShapeBox box = Box with { Center = Box.Center + new PointD (offset, offset) };

		return Shape
			.CreatePath (width, height, CornerSize)
			.Transform (p => box.ToCanvas (new (scaleX * (p.X - width / 2), scaleY * (p.Y - height / 2))));
	}

	public LayerObjectImage CreateImage ()
	{
		ShapePath path = CreatePath ();
		ToolFill outline = new (OutlineColor, FillColor, FillPattern);
		ToolFill area = new (FillColor, OutlineColor, FillPattern);
		return new (GetArea (path), g => Draw (g, path, HasOutline ? area : outline, outline));
	}

	private void Draw (Context g, ShapePath path, ToolFill area, ToolFill outline)
	{
		g.Save ();

		g.Antialias = UseAntialiasing ? Antialias.Subpixel : Antialias.None;

		if (Style != ShapeFillStyle.Outline) {
			g.FillRule = path.FillRule;
			path.AppendTo (g, filledPartsOnly: true);
			area.SetAsSource (g);
			g.Fill ();
		}

		if (HasOutline) {
			SetLineStyle (g);
			path.AppendTo (g);
			outline.SetAsSource (g);
			g.Stroke ();
		}

		g.Restore ();
	}

	/// <summary>
	/// Calculates which pixels can be changed by the drawing.
	/// </summary>
	private RectangleI GetArea (ShapePath path)
	{
		if (!HasOutline)
			return Enlarge (path.Bounds);

		using ImageSurface surface = CairoExtensions.CreateImageSurface (Format.A8, 1, 1);
		using Context g = new (surface);

		SetLineStyle (g);
		path.AppendTo (g);
		RectangleD outline = g.StrokeExtents ();

		RectangleI area = Enlarge (path.Bounds);

		return outline is { Width: > 0, Height: > 0 } ? area.Union (Enlarge (outline)) : area;
	}

	private void SetLineStyle (Context g)
	{
		g.LineWidth = LineWidth;
		g.LineJoin = LineJoin.Miter;
		g.LineCap = LineCap.Butt;
		g.SetDashFromString (DashPattern, LineWidth);
	}

	private static RectangleI Enlarge (RectangleD area)
	{
		int left = (int) Math.Floor (area.X) - 1;
		int top = (int) Math.Floor (area.Y) - 1;
		int right = (int) Math.Ceiling (area.X + area.Width) + 1;
		int bottom = (int) Math.Ceiling (area.Y + area.Height) + 1;
		return new (left, top, right - left, bottom - top);
	}
}
