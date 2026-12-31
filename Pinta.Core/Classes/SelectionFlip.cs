using System;
using System.Collections.Generic;
using System.Linq;
using Cairo;
using ClipperLib;

namespace Pinta.Core;

/// <summary>
/// How a selection that consists of several areas is flipped.
/// </summary>
public enum SelectionFlipScope
{
	/// <summary>
	/// All areas are mirrored across the axis in the center of the whole selection.
	/// </summary>
	Global,

	/// <summary>
	/// Each area is mirrored across the axis in its own center.
	/// </summary>
	Local,
}

/// <summary>
/// Mirrors the selected areas and the pixels inside of them.
/// </summary>
public sealed class SelectionFlip
{
	/// <summary>
	/// An outline together with the outlines of its holes, and the axis across which it is mirrored.
	/// </summary>
	private readonly record struct Area (List<List<IntPoint>> Polygons, RectangleD Bounds, Matrix Mirror);

	private readonly DocumentSelection original;
	private readonly IReadOnlyList<Area> areas;

	/// <param name="isHorizontal">Whether left and right are exchanged. Otherwise, top and bottom are exchanged.</param>
	public SelectionFlip (DocumentSelection selection, bool isHorizontal, SelectionFlipScope scope)
	{
		original = selection;

		areas = [.. FindAreas (selection.SelectionPolygons, scope).Select (polygons => {
			RectangleD bounds = DocumentSelection.GetBounds (polygons);
			return new Area (polygons, bounds, CreateMirror (bounds, isHorizontal));
		})];

		Selection = CreateSelection ();
	}

	/// <summary>
	/// The mirrored selection.
	/// </summary>
	public DocumentSelection Selection { get; }

	/// <summary>
	/// Divides a selection into its separate areas. Areas that touch each other along an edge are one area.
	/// </summary>
	private static List<List<List<IntPoint>>> FindAreas (List<List<IntPoint>> polygons, SelectionFlipScope scope)
	{
		// The outlines get a direction that depends on whether they are the outside of an area or a hole.
		Clipper clipper = new ();
		clipper.AddPaths (polygons, PolyType.ptSubject, true);
		PolyTree tree = new ();
		clipper.Execute (ClipType.ctUnion, tree, PolyFillType.pftEvenOdd);

		if (scope == SelectionFlipScope.Global)
			return tree.Total == 0 ? [] : [Clipper.PolyTreeToPaths (tree)];

		List<List<List<IntPoint>>> result = [];
		AddAreas (tree, result);
		return result;
	}

	private static void AddAreas (PolyNode parent, List<List<List<IntPoint>>> result)
	{
		foreach (PolyNode outline in parent.Childs) {

			result.Add ([outline.Contour, .. outline.Childs.Select (hole => hole.Contour)]);

			// There can be further areas inside of the holes.
			foreach (PolyNode hole in outline.Childs)
				AddAreas (hole, result);
		}
	}

	/// <summary>
	/// The axis is always in the middle or at the edge of a pixel, so that each pixel is moved to exactly one other pixel.
	/// </summary>
	private static Matrix CreateMirror (RectangleD bounds, bool isHorizontal)
	{
		// Rounding to an even number has the effect that the same position is reached again by flipping twice.
		Matrix result = CairoExtensions.CreateIdentityMatrix ();

		if (isHorizontal)
			result.Init (-1, 0, 0, 1, Math.Round (2 * bounds.X + bounds.Width, MidpointRounding.ToEven), 0);
		else
			result.Init (1, 0, 0, -1, 0, Math.Round (2 * bounds.Y + bounds.Height, MidpointRounding.ToEven));

		return result;
	}

	private DocumentSelection CreateSelection ()
	{
		// Mirrored areas can overlap each other. Mirroring reverses the direction of the outlines,
		// but this doesn't matter as long as it is the same for all of them.
		Clipper clipper = new ();

		foreach (Area area in areas)
			clipper.AddPaths (DocumentSelection.TransformPolygons (area.Polygons, area.Mirror), PolyType.ptSubject, true);

		List<List<IntPoint>> polygons = [];
		clipper.Execute (ClipType.ctUnion, polygons, PolyFillType.pftNonZero);

		return new DocumentSelection {
			SelectionPolygons = polygons,
			HandleBounds = GetHandleBounds (),
			Visible = original.Visible,
		};
	}

	/// <summary>
	/// The handles of the selection tools can belong to one of several areas.
	/// </summary>
	private RectangleD GetHandleBounds ()
	{
		RectangleD bounds = original.HandleBounds;
		PointD center = bounds.GetCenter ();

		foreach (Area area in areas) {
			if (!area.Bounds.ContainsPoint (center))
				continue;

			return RectangleD.FromPoints (
				area.Mirror.TransformPoint (bounds.Location ()),
				area.Mirror.TransformPoint (bounds.EndLocation ()));
		}

		return bounds;
	}

	/// <summary>
	/// Mirrors the pixels inside of the original selection.
	/// </summary>
	public void Apply (ImageSurface surface)
	{
		RectangleI changed = original.GetPixelBounds ()
			.Union (Selection.GetPixelBounds ())
			.Intersect (surface.GetBounds ());

		if (changed.IsEmpty)
			return;

		using ImageSurface mask = CairoExtensions.CreateImageSurface (Format.Argb32, changed.Width, changed.Height);
		using ImageSurface mirrored = CairoExtensions.CreateImageSurface (Format.Argb32, changed.Width, changed.Height);

		using (Context g = new (mask)) {
			g.Translate (-changed.X, -changed.Y);
			original.Clip (g);
			g.SetSourceColor (new Color (0, 0, 0));
			g.Paint ();
		}

		using (Context g = new (mirrored)) {
			g.Translate (-changed.X, -changed.Y);

			foreach (Area area in areas) {
				g.Save ();
				g.Transform (area.Mirror);

				DocumentSelection.Clip (g, area.Polygons);
				g.SetSourceSurface (surface, ResamplingMode.NearestNeighbor);
				g.Paint ();
				g.Restore ();
			}
		}

		mask.Flush ();
		mirrored.Flush ();
		surface.Flush ();

		ReadOnlySpan<ColorBgra> mask_data = mask.GetReadOnlyPixelData ();
		ReadOnlySpan<ColorBgra> mirrored_data = mirrored.GetReadOnlyPixelData ();
		Span<ColorBgra> data = surface.GetPixelData ();

		for (int y = 0; y < changed.Height; y++) {

			Span<ColorBgra> row = data.Slice ((changed.Y + y) * surface.Width + changed.X, changed.Width);
			ReadOnlySpan<ColorBgra> mask_row = mask_data.Slice (y * changed.Width, changed.Width);
			ReadOnlySpan<ColorBgra> mirrored_row = mirrored_data.Slice (y * changed.Width, changed.Width);

			for (int x = 0; x < row.Length; x++)
				row[x] = Combine (row[x], mask_row[x].A, mirrored_row[x]);
		}

		surface.MarkDirty (changed);
	}

	/// <summary>
	/// The original pixel is removed as far as it was selected, or as far as it is covered by the new pixel. If both
	/// apply to the smooth edge of an area, the edge must not become transparent, so the effects are not added up.
	/// </summary>
	private static ColorBgra Combine (ColorBgra original, byte selected, ColorBgra mirrored)
	{
		int remaining = 255 - Math.Max (selected, mirrored.A);

		return remaining switch {
			0 => mirrored,
			255 => original,
			_ => ColorBgra.FromBgra (
				Mix (original.B, mirrored.B),
				Mix (original.G, mirrored.G),
				Mix (original.R, mirrored.R),
				Mix (original.A, mirrored.A)),
		};

		byte Mix (byte below, byte above)
			=> (byte) Math.Min (255, above + (below * remaining + 127) / 255);
	}
}
