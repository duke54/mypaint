//
// DocumentSelection.cs
//
// Author:
//       Andrew Davis <andrew.3.1415@gmail.com>
//
// Copyright (c) 2012 Andrew Davis, GSoC 2012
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
using Cairo;
using ClipperLib;

namespace Pinta.Core;

public sealed class DocumentSelection
{
	/// <summary>
	/// The coordinates in <see cref="SelectionPolygons"/> are whole numbers, because Clipper doesn't support
	/// anything else. Therefore, each pixel is divided into this number of steps.
	/// </summary>
	public const int StepsPerPixel = 256;

	internal DocumentSelection ()
	{
	}

	/// <summary>
	/// Whether pixels at the edge of a selection can be partially selected.
	/// Otherwise, each pixel is either completely selected or not selected at all.
	/// </summary>
	public static bool UseAntialiasing { get; set; } = true;

	private Path? selection_path;

	/// <summary>
	/// The outlines of the selected areas. See <see cref="CreatePolygonPoint"/> for the coordinates.
	/// </summary>
	public List<List<IntPoint>> SelectionPolygons { get; set; } = [];
	public Clipper SelectionClipper { get; } = new ();

	/// <summary>
	/// Bounding rectangle which is used by tools to display interactive
	/// handles for manipulating the selection.
	/// <remarks>
	/// This might not reflect the bounds of the entire selection, for example
	/// when creating a rectangle selection in "union" mode.
	/// </remarks>
	/// </summary>
	public RectangleD HandleBounds { get; set; }

	/// <summary>
	/// The box with the handles of the move tools. It is only set after the selection has been changed by one of
	/// these tools, because its rotation can't be determined from the polygons.
	/// </summary>
	public ShapeBox? TransformBox { get; set; }

	private bool visible = true;
	public bool Visible {
		get => visible;
		set {
			visible = value;

			// Notify any listeners.
			SelectionModified?.Invoke (this, EventArgs.Empty);
		}
	}

	public Path SelectionPath {
		get {
			if (selection_path == null) {
				using Context g = CairoExtensions.CreatePathContext ();
				AppendPolygons (g, SelectionPolygons);
				selection_path = g.CopyPath ();
			}

			return selection_path;
		}
	}

	public event EventHandler? SelectionModified;

	/// <summary>
	/// Indicate that the selection has changed.
	/// </summary>
	public void MarkDirty ()
	{
		selection_path = null;
		TransformBox = null;

		// Notify any listeners.
		SelectionModified?.Invoke (this, EventArgs.Empty);
	}

	/// <summary>
	/// Limits the following drawing operations to the selected area.
	/// </summary>
	public void Clip (Context g)
	{
		g.AppendPath (SelectionPath);
		ClipPath (g);
	}

	/// <summary>
	/// Limits the following drawing operations to some of the selected areas.
	/// </summary>
	internal static void Clip (Context g, List<List<IntPoint>> polygons)
	{
		AppendPolygons (g, polygons);
		ClipPath (g);
	}

	private static void ClipPath (Context g)
	{
		Antialias antialias = g.Antialias;

		// Cairo stores this value together with the clip region.
		g.Antialias = UseAntialiasing ? Antialias.Default : Antialias.None;
		g.FillRule = FillRule.EvenOdd;
		g.Clip ();

		g.Antialias = antialias;
	}

	private static void AppendPolygons (Context g, List<List<IntPoint>> polygons)
	{
		foreach (List<IntPoint> polygon in polygons) {

			if (polygon.Count == 0)
				continue;

			g.NewSubPath ();

			foreach (IntPoint point in polygon) {
				PointD position = GetPosition (point);
				g.LineTo (position.X, position.Y);
			}

			g.ClosePath ();
		}
	}

	/// <summary>
	/// Converts a position on the canvas to a point of <see cref="SelectionPolygons"/>.
	/// </summary>
	public static IntPoint CreatePolygonPoint (double x, double y)
		=> new ((long) Math.Round (x * StepsPerPixel), (long) Math.Round (y * StepsPerPixel));

	/// <summary>
	/// Converts a point of <see cref="SelectionPolygons"/> to a position on the canvas.
	/// </summary>
	public static PointD GetPosition (IntPoint point)
		=> new ((double) point.X / StepsPerPixel, (double) point.Y / StepsPerPixel);

	public static DocumentSelection FromPolygons (List<List<IntPoint>> polygons)
		=> new () { SelectionPolygons = polygons };

	/// <summary>
	/// Creates a copy at a different position.
	/// </summary>
	public DocumentSelection Move (PointI distance)
	{
		Matrix transform = CairoExtensions.CreateIdentityMatrix ();
		transform.Translate (distance.X, distance.Y);
		return Transform (transform);
	}

	/// <summary>
	/// Whether exactly the pixels within a rectangle are selected.
	/// </summary>
	internal bool IsRectangle (RectangleI area)
	{
		if (SelectionPolygons is not [{ Count: 4 or 5 } polygon])
			return false;

		IntPoint start = CreatePolygonPoint (area.X, area.Y);
		IntPoint end = CreatePolygonPoint (area.X + area.Width, area.Y + area.Height);

		return
			polygon.TrueForAll (p => (p.X == start.X || p.X == end.X) && (p.Y == start.Y || p.Y == end.Y))
			&& new HashSet<IntPoint> (polygon).Count == 4;
	}

	/// <summary>
	/// Makes a copy of the Selection.
	/// </summary>
	public DocumentSelection Clone ()
	{
		return new () {
			SelectionPolygons = [.. SelectionPolygons],
			HandleBounds = HandleBounds,
			TransformBox = TransformBox,
			visible = visible,
		};
	}

	/// <summary>
	/// Convert a Pinta Polygon set (Point[][]) to a Clipper Polygon collection (List[List[IntPoint]]).
	/// </summary>
	/// <param name="pintaPolygonSet">A Pinta Polygon set.</param>
	/// <returns>A Clipper Polygon collection.</returns>
	public static List<List<IntPoint>> ConvertToPolygons (IReadOnlyList<IReadOnlyList<PointI>> pintaPolygonSet)
	{
		List<List<IntPoint>> newPolygons = new (pintaPolygonSet.Count);
		foreach (var pA in pintaPolygonSet) {
			List<IntPoint> newPolygon = new (pA.Count);
			foreach (PointI p in pA) {
				newPolygon.Add (CreatePolygonPoint (p.X, p.Y));
			}
			newPolygons.Add (newPolygon);
		}
		return newPolygons;
	}

	/// <summary>
	/// Return a transformed copy of the selection.
	/// </summary>
	public DocumentSelection Transform (Matrix transform)
	{
		// Note this currently doesn't behave well with rotations, since we only
		// store an axis-aligned bounding rectangle.
		RectangleD transformedBounds = RectangleD.FromPoints (
			transform.TransformPoint (HandleBounds.Location ()),
			transform.TransformPoint (HandleBounds.EndLocation ()));

		return new () {
			SelectionPolygons = TransformPolygons (SelectionPolygons, transform),
			HandleBounds = transformedBounds,
			visible = visible,
		};
	}

	internal static List<List<IntPoint>> TransformPolygons (List<List<IntPoint>> polygons, Matrix transform)
	{
		List<List<IntPoint>> result = new (polygons.Count);

		foreach (List<IntPoint> polygon in polygons) {
			List<IntPoint> transformed = new (polygon.Count);

			foreach (IntPoint point in polygon) {
				(double x, double y) = GetPosition (point);
				transform.TransformPoint (ref x, ref y);
				transformed.Add (CreatePolygonPoint (x, y));
			}

			result.Add (transformed);
		}

		return result;
	}

	/// <summary>
	/// Create an elliptical Selection from a bounding Rectangle.
	/// </summary>
	/// <param name="r">The bounding Rectangle surrounding the ellipse.</param>
	public void CreateEllipseSelection (RectangleD r)
	{
		// The distance between the sides of the polygon and the ellipse is less than a hundredth of a pixel.
		const double SMALLEST_DISTANCE = 0.01;

		double radiusX = r.Width / 2;
		double radiusY = r.Height / 2;
		PointD center = r.GetCenter ();

		// The distance between a circle and a side of a polygon is r * (1 - cos (angle / 2)), which is about r * angle^2 / 8.
		double largestAngle = Math.Sqrt (8 * SMALLEST_DISTANCE / Math.Max (1, Math.Max (radiusX, radiusY)));

		// All four quarters have the same number of points, so that the polygon is symmetrical.
		int count = 4 * (int) Math.Ceiling (Math.PI / 2 / largestAngle);

		List<IntPoint> polygon = new (count + 1);

		for (int i = 0; i < count; i++) {
			(double sin, double cos) = Math.SinCos (2 * Math.PI * i / count);
			polygon.Add (CreatePolygonPoint (center.X + radiusX * cos, center.Y - radiusY * sin));
		}

		// The first point is repeated at the end of all polygons.
		polygon.Add (polygon[0]);

		SelectionPolygons.Clear ();
		SelectionPolygons.Add (polygon);
		MarkDirty ();
	}

	/// <summary>
	/// Create a rectangular Selection from a Rectangle.
	/// </summary>
	/// <param name="r">The Rectangle.</param>
	public void CreateRectangleSelection (RectangleD r)
	{
		SelectionPolygons.Clear ();
		SelectionPolygons.Add (CreateRectanglePolygon (r));

		HandleBounds = r;

		MarkDirty ();
	}

	/// <summary>
	/// Inverts the selection.
	/// </summary>
	/// <param name='imageSize'>
	/// The size of the document.
	/// </param>
	public void Invert (Size imageSize)
	{
		List<List<IntPoint>> resultingPolygons = [];

		var documentPolygon = CreateRectanglePolygon (new RectangleD (0, 0, imageSize.Width, imageSize.Height));

		// Create a rectangle that is the size of the entire image,
		// and subtract all of the polygons in the current selection from it.
		SelectionClipper.AddPath (documentPolygon, PolyType.ptSubject, true);
		SelectionClipper.AddPaths (SelectionPolygons, PolyType.ptClip, true);
		SelectionClipper.Execute (ClipType.ctDifference, resultingPolygons);

		SelectionClipper.Clear ();

		SelectionPolygons = resultingPolygons;
		MarkDirty ();
	}

	/// <summary>
	/// Removes the parts of the selection that are outside of the image.
	/// </summary>
	/// <returns>Whether any part of the selection remains.</returns>
	internal bool LimitToImage (Size imageSize)
	{
		List<List<IntPoint>> resultingPolygons = [];

		SelectionClipper.AddPaths (SelectionPolygons, PolyType.ptSubject, true);
		SelectionClipper.AddPath (CreateRectanglePolygon (new RectangleD (0, 0, imageSize.Width, imageSize.Height)), PolyType.ptClip, true);
		SelectionClipper.Execute (ClipType.ctIntersection, resultingPolygons);
		SelectionClipper.Clear ();

		SelectionPolygons = resultingPolygons;
		HandleBounds = GetBounds ();
		MarkDirty ();

		return resultingPolygons.Count > 0;
	}

	/// <summary>
	/// Expands or contracts the selection by a specified amount.
	/// </summary>
	/// <param name='delta'>
	/// The amount to expand the selection by. A positive value will expand the selection, and a negative value will contract the selection.
	/// </param>
	public void Offset (double delta)
	{
		// Remove any self-intersections from the selection polygons.
		List<List<IntPoint>> simplePolygons = [];

		SelectionClipper.AddPaths (SelectionPolygons, PolyType.ptSubject, true);
		SelectionClipper.Execute (ClipType.ctUnion, simplePolygons, PolyFillType.pftNonZero, PolyFillType.pftNonZero);
		SelectionClipper.Clear ();

		// Expand or contract the selection by the specified amount.
		List<List<IntPoint>> offsetPolygons = [];

		ClipperOffset clipperOffset = new ();
		clipperOffset.AddPaths (simplePolygons, JoinType.jtMiter, EndType.etClosedPolygon);
		clipperOffset.Execute (ref offsetPolygons, delta * StepsPerPixel);

		SelectionPolygons = offsetPolygons;
		MarkDirty ();
	}

	private static List<IntPoint> CreateRectanglePolygon (RectangleD r)
	{
		// The 4 corners of the Rectangle.
		int corner1X = (int) Math.Round (r.X);
		int corner1Y = (int) Math.Round (r.Y);
		int corner2X = (int) Math.Round (r.X + r.Width);
		int corner2Y = (int) Math.Round (r.Y + r.Height);

		// Store each of the 4 corners of the Rectangle in the Polygon, and then store
		// the first corner again. It is important to note that the order of the
		// corners being added (clockwise) and the first/last Point being the same
		// should be kept this way; otherwise, problems could result.
		List<IntPoint> newPolygon = [
			CreatePolygonPoint (corner1X, corner1Y),
			CreatePolygonPoint (corner2X, corner1Y),
			CreatePolygonPoint (corner2X, corner2Y),
			CreatePolygonPoint (corner1X, corner2Y),
			CreatePolygonPoint (corner1X, corner1Y)
		];

		return newPolygon;
	}

	/// <summary>
	/// Resets the selection.
	/// </summary>
	public void Clear ()
	{
		SelectionPolygons.Clear ();
		HandleBounds = RectangleD.Zero;
		MarkDirty ();
	}

	/// <summary>
	/// Returns the smallest rectangle that contains all pixels which are at least partially selected.
	/// </summary>
	public RectangleI GetPixelBounds ()
	{
		RectangleD bounds = GetBounds ();
		int left = (int) Math.Floor (bounds.X);
		int top = (int) Math.Floor (bounds.Y);
		int right = (int) Math.Ceiling (bounds.X + bounds.Width);
		int bottom = (int) Math.Ceiling (bounds.Y + bounds.Height);
		return new (left, top, right - left, bottom - top);
	}

	/// <summary>
	/// Returns a rectangle that encloses the entire selection.
	/// </summary>
	public RectangleD GetBounds () => GetBounds (SelectionPolygons);

	internal static RectangleD GetBounds (List<List<IntPoint>> polygons)
	{
		double minX = double.MaxValue;
		double minY = double.MaxValue;
		double maxX = double.MinValue;
		double maxY = double.MinValue;

		// Calculate the minimum rectangular bounds that surround the current selection.
		foreach (List<IntPoint> li in polygons) {
			foreach (IntPoint ip in li) {
				(double x, double y) = GetPosition (ip);
				minX = Math.Min (minX, x);
				minY = Math.Min (minY, y);
				maxX = Math.Max (maxX, x);
				maxY = Math.Max (maxY, y);
			}
		}

		// Invalid (empty) rectangle - avoid overflow from maxX - minX
		if (minX > maxX || minY > maxY)
			return new ();

		return new (
			minX,
			minY,
			maxX - minX,
			maxY - minY);
	}
}
