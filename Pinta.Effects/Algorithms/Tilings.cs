using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Divides an area into polygons.
/// </summary>
internal static class Tilings
{
	private static readonly double triangle_height = Math.Sqrt (3) / 2;

	/// <param name="area">The area that is covered by the tiles. Some of the tiles are outside of it.</param>
	/// <param name="size">The approximate width of a tile</param>
	/// <param name="anchor">The position at which the pattern begins</param>
	/// <param name="seed">Used by the irregular shapes</param>
	/// <returns>The corners of each tile</returns>
	public static IEnumerable<PointD[]> Create (MosaicTileShape shape, RectangleD area, double size, PointD anchor, int seed)
	{
		// The shapes are defined with a tile size of 1.
		Bounds bounds = new (
			(area.X - anchor.X) / size,
			(area.Y - anchor.Y) / size,
			(area.X + area.Width - anchor.X) / size,
			(area.Y + area.Height - anchor.Y) / size);

		IEnumerable<PointD[]> tiles = shape switch {
			MosaicTileShape.Square => Repeat (bounds, new (1, 0), new (0, 1), Rectangle (0, 0, 1, 1)),
			MosaicTileShape.Brick => Repeat (bounds, new (1, 0), new (0.5, 0.5), Rectangle (0, 0, 1, 0.5)),
			MosaicTileShape.Ashlar => CreateAshlar (bounds, seed),
			MosaicTileShape.Basketweave => Repeat (bounds, new (1, 1), new (1, -1),
				Rectangle (0, 0, 1, 0.5), Rectangle (0, 0.5, 1, 0.5),
				Rectangle (1, 0, 0.5, 1), Rectangle (1.5, 0, 0.5, 1)),
			MosaicTileShape.Herringbone => Repeat (bounds, new (2, 0), new (-0.5, 0.5),
				Rectangle (0, 0, 1, 0.5), Rectangle (1, 0, 0.5, 1)),
			MosaicTileShape.Versailles => CreatePolyominoes (bounds, 0.5, 10, versailles_pieces, isExact: false, seed),
			MosaicTileShape.Triangle => Repeat (bounds, new (1, 0), new (0.5, triangle_height),
				[new (0, 0), new (1, 0), new (0.5, triangle_height)],
				[new (1, 0), new (1.5, triangle_height), new (0.5, triangle_height)]),
			MosaicTileShape.Diamond => Repeat (bounds, new (0.5, 0.75), new (0.5, -0.75),
				[[new (0, 0), new (0.5, -0.75), new (1, 0), new (0.5, 0.75)]]),
			MosaicTileShape.Hexagon => Repeat (bounds, new (1, 0), new (0.5, triangle_height), Hexagon ()),
			MosaicTileShape.OctagonSquare => CreateOctagons (bounds),
			MosaicTileShape.SnubSquare => Repeat (bounds.Scaled (1 / SNUB_SQUARE_EDGE), new (snub_square_period, 0), new (0, snub_square_period), CreateSnubSquare ())
				.Select (tile => Scale (tile, SNUB_SQUARE_EDGE)),
			MosaicTileShape.Pythagorean => Repeat (bounds, new (1, 0.5), new (-0.5, 1),
				Rectangle (0, 0, 1, 1), Rectangle (1, 0, 0.5, 0.5)),
			MosaicTileShape.Cairo => Repeat (bounds.Scaled (1 / SNUB_SQUARE_EDGE), new (snub_square_period, 0), new (0, snub_square_period), CreateCairo ())
				.Select (tile => Scale (tile, SNUB_SQUARE_EDGE)),
			MosaicTileShape.TumblingBlocks => Repeat (bounds, new (1, 0), new (0.5, triangle_height), CreateTumblingBlocks ()),
			MosaicTileShape.FishScale => Repeat (bounds, new (1, 0), new (0.5, 0.5), CreateFishScale (size)),
			MosaicTileShape.Tetromino => CreatePolyominoes (bounds, 0.5, 8, tetrominoes, isExact: true, seed),
			MosaicTileShape.Pentomino => CreatePolyominoes (bounds, 0.45, 10, pentominoes, isExact: true, seed),
			MosaicTileShape.Penrose => CreatePenrose (bounds),
			MosaicTileShape.Mondrian => CreateMondrian (bounds, seed),
			MosaicTileShape.Cobblestone => CreateVoronoiCells (bounds, jitter: 0.7, seed).Select (cell => RoundCorners (cell, 2)),
			MosaicTileShape.Amphitheater => CreateRings (bounds, size),
			_ => throw new InvalidEnumArgumentException (nameof (shape), (int) shape, typeof (MosaicTileShape)),
		};

		return tiles.Select (tile => Array.ConvertAll (tile, point => new PointD (anchor.X + point.X * size, anchor.Y + point.Y * size)));
	}

	/// <summary>
	/// Divides an area into irregular cells. Each cell contains the positions that are closest to its center.
	/// </summary>
	public static IEnumerable<PointD[]> CreateCells (RectangleD area, double size, int seed)
		=>
			CreateVoronoiCells (new Bounds (0, 0, area.Width / size, area.Height / size), jitter: 1, seed)
			.Select (tile => Array.ConvertAll (tile, point => new PointD (area.X + point.X * size, area.Y + point.Y * size)));

	private readonly record struct Bounds (double Left, double Top, double Right, double Bottom)
	{
		public Bounds Scaled (double factor)
			=> new (Left * factor, Top * factor, Right * factor, Bottom * factor);

		public bool Intersects (PointD[] polygon)
		{
			double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
			foreach (PointD point in polygon) {
				left = Math.Min (left, point.X);
				right = Math.Max (right, point.X);
				top = Math.Min (top, point.Y);
				bottom = Math.Max (bottom, point.Y);
			}
			return left <= Right && right >= Left && top <= Bottom && bottom >= Top;
		}
	}

	private static PointD[] Rectangle (double x, double y, double width, double height)
		=> [new (x, y), new (x + width, y), new (x + width, y + height), new (x, y + height)];

	private static PointD[] Move (PointD[] polygon, PointD offset)
		=> Array.ConvertAll (polygon, point => point + offset);

	private static PointD[] Scale (PointD[] polygon, double factor)
		=> Array.ConvertAll (polygon, point => new PointD (point.X * factor, point.Y * factor));

	private static PointD FromAngle (double degrees, double radius)
		=> new (radius * Math.Cos (degrees * Math.PI / 180), radius * Math.Sin (degrees * Math.PI / 180));

	/// <summary>
	/// Fills the area with copies of some tiles, which are moved by multiples of two offsets.
	/// </summary>
	private static IEnumerable<PointD[]> Repeat (Bounds bounds, PointD offset1, PointD offset2, params PointD[][] tiles)
	{
		double determinant = offset1.X * offset2.Y - offset1.Y * offset2.X;

		// Multiples of the offsets for the corners of the area
		PointD[] corners = Array.ConvertAll (
			Rectangle (bounds.Left, bounds.Top, bounds.Right - bounds.Left, bounds.Bottom - bounds.Top),
			corner => new PointD (
				(corner.X * offset2.Y - corner.Y * offset2.X) / determinant,
				(corner.Y * offset1.X - corner.X * offset1.Y) / determinant));

		// The tiles are not larger than twice the offsets.
		const int MARGIN = 3;
		int first1 = (int) Math.Floor (corners.Min (corner => corner.X)) - MARGIN;
		int last1 = (int) Math.Ceiling (corners.Max (corner => corner.X)) + MARGIN;
		int first2 = (int) Math.Floor (corners.Min (corner => corner.Y)) - MARGIN;
		int last2 = (int) Math.Ceiling (corners.Max (corner => corner.Y)) + MARGIN;

		for (int i = first1; i <= last1; i++) {
			for (int j = first2; j <= last2; j++) {
				PointD offset = new (i * offset1.X + j * offset2.X, i * offset1.Y + j * offset2.Y);
				foreach (PointD[] tile in tiles) {
					PointD[] moved = Move (tile, offset);
					if (bounds.Intersects (moved))
						yield return moved;
				}
			}
		}
	}

	private static PointD[] Hexagon ()
		=> [.. Enumerable.Range (0, 6).Select (i => FromAngle (30 + 60 * i, 1 / Math.Sqrt (3)))];

	private static PointD[][] CreateTumblingBlocks ()
	{
		PointD[] hexagon = Hexagon ();
		return [
			[PointD.Zero, hexagon[0], hexagon[1], hexagon[2]],
			[PointD.Zero, hexagon[2], hexagon[3], hexagon[4]],
			[PointD.Zero, hexagon[4], hexagon[5], hexagon[0]],
		];
	}

	private static IEnumerable<PointD[]> CreateOctagons (Bounds bounds)
	{
		// The distance between a corner of the octagon and the corner of the square around it
		double cut = 1 - Math.Sqrt (0.5);

		PointD[] octagon = [
			new (cut, 0), new (1 - cut, 0), new (1, cut), new (1, 1 - cut),
			new (1 - cut, 1), new (cut, 1), new (0, 1 - cut), new (0, cut),
		];
		PointD[] square = [new (cut, 0), new (0, cut), new (-cut, 0), new (0, -cut)];

		return Repeat (bounds, new (1, 0), new (0, 1), octagon, square);
	}

	#region Snub square and Cairo tiling

	// In the snub square tiling, two squares and three triangles meet at each corner.
	// All edges have a length of 1 here.
	private const double SNUB_SQUARE_EDGE = 0.7;
	private static readonly double snub_square_period = Math.Sqrt (2 + Math.Sqrt (3));

	private static PointD[][] CreateSnubSquare ()
	{
		double radius = Math.Sqrt (0.5);
		PointD center = new (snub_square_period / 2, snub_square_period / 2);

		PointD[] square1 = [.. Enumerable.Range (0, 4).Select (i => FromAngle (30 + 90 * i, radius))];
		PointD[] square2 = [.. Enumerable.Range (0, 4).Select (i => center + FromAngle (60 + 90 * i, radius))];

		// There is a triangle at each edge of the first square.
		IEnumerable<PointD[]> triangles = Enumerable.Range (0, 4).Select (i => new[] {
			square1[i],
			square1[(i + 1) % 4],
			FromAngle (75 + 90 * i, 0.5 + triangle_height),
		});

		return [square1, square2, .. triangles];
	}

	/// <summary>
	/// The corners of the Cairo tiling are the centers of the tiles of the snub square tiling.
	/// </summary>
	private static PointD[][] CreateCairo ()
	{
		PointD[][] tiles = CreateSnubSquare ();

		List<PointD[]> surrounding = [];
		for (int x = -1; x <= 1; x++)
			for (int y = -1; y <= 1; y++)
				surrounding.AddRange (tiles.Select (tile => Move (tile, new (x * snub_square_period, y * snub_square_period))));

		return [.. tiles[0].Select (corner =>
			surrounding
			.Where (tile => tile.Any (point => (point - corner).Magnitude () < 1e-6))
			.Select (tile => new PointD (tile.Average (point => point.X), tile.Average (point => point.Y)))
			.OrderBy (center => Math.Atan2 (center.Y - corner.Y, center.X - corner.X))
			.ToArray ())];
	}

	#endregion

	private static PointD[] CreateFishScale (double size)
	{
		const double RADIUS = 0.5;
		int steps = Math.Clamp ((int) Math.Sqrt (size) * 2, 4, 24);

		// A half circle at the bottom, and the lower quarters of the two scales above
		IEnumerable<PointD> bottom = Enumerable.Range (0, 2 * steps).Select (i => FromAngle (90.0 * i / steps, RADIUS));
		IEnumerable<PointD> left = Enumerable.Range (0, steps).Select (i => new PointD (-0.5, -0.5) + FromAngle (90 - 90.0 * i / steps, RADIUS));
		IEnumerable<PointD> right = Enumerable.Range (0, steps).Select (i => new PointD (0.5, -0.5) + FromAngle (180 - 90.0 * i / steps, RADIUS));

		return [.. bottom, .. left, .. right];
	}

	/// <summary>
	/// Rows of stones with the same height and different widths
	/// </summary>
	private static IEnumerable<PointD[]> CreateAshlar (Bounds bounds, int seed)
	{
		const double ROW_HEIGHT = 0.6;

		int first = (int) Math.Floor (bounds.Top / ROW_HEIGHT);
		int last = (int) Math.Ceiling (bounds.Bottom / ROW_HEIGHT);

		for (int row = first; row < last; row++) {
			Random random = new (PolygonMosaic.HashCode (seed, row));
			double x = bounds.Left - 2 * random.NextDouble ();
			while (x < bounds.Right) {
				double width = 0.6 + 1.2 * random.NextDouble ();
				yield return Rectangle (x, row * ROW_HEIGHT, width, ROW_HEIGHT);
				x += width;
			}
		}
	}

	/// <summary>
	/// Divides the area into smaller and smaller rectangles.
	/// </summary>
	private static IEnumerable<PointD[]> CreateMondrian (Bounds bounds, int seed)
	{
		Random random = new (seed);
		Stack<Bounds> remaining = new ([bounds]);

		while (remaining.TryPop (out Bounds current)) {

			double width = current.Right - current.Left;
			double height = current.Bottom - current.Top;
			double limit = 1 + 1.5 * random.NextDouble ();

			if (width <= limit && height <= limit) {
				yield return Rectangle (current.Left, current.Top, width, height);
				continue;
			}

			// The parts are at least half as large as a normal tile.
			bool isVertical = width > height * (0.6 + 0.8 * random.NextDouble ());
			double length = isVertical ? width : height;
			double part = length <= 1 ? length / 2 : 0.5 + (length - 1) * random.NextDouble ();

			if (isVertical) {
				remaining.Push (current with { Right = current.Left + part });
				remaining.Push (current with { Left = current.Left + part });
			} else {
				remaining.Push (current with { Bottom = current.Top + part });
				remaining.Push (current with { Top = current.Top + part });
			}
		}
	}

	/// <summary>
	/// A round tile in the middle, and rings of tiles around it
	/// </summary>
	private static IEnumerable<PointD[]> CreateRings (Bounds bounds, double size)
	{
		double farthest = 0;
		foreach (double x in new[] { bounds.Left, bounds.Right })
			foreach (double y in new[] { bounds.Top, bounds.Bottom })
				farthest = Math.Max (farthest, new PointD (x, y).Magnitude ());

		const double CENTER_RADIUS = 0.6;
		yield return CreateRingTile (0, CENTER_RADIUS, 0, 2 * Math.PI);

		int ring = 0;
		for (double inner = CENTER_RADIUS; inner < farthest; inner++, ring++) {

			int count = Math.Max (3, (int) Math.Round (2 * Math.PI * (inner + 0.5) / 1.2));
			double angle = 2 * Math.PI / count;
			double start = ring % 2 == 0 ? 0 : angle / 2;

			for (int i = 0; i < count; i++) {
				PointD[] tile = CreateRingTile (inner, inner + 1, start + i * angle, angle);
				if (bounds.Intersects (tile))
					yield return tile;
			}
		}

		PointD[] CreateRingTile (double inner, double outer, double start, double angle)
		{
			// Straight lines replace the curves. They differ by about 1/100 of a pixel.
			PointD[] outerArc = CreateArc (outer);
			PointD[] innerArc = inner > 0 ? CreateArc (inner) : [];
			Array.Reverse (innerArc);
			return [.. outerArc, .. innerArc];

			PointD[] CreateArc (double radius)
			{
				double step = Math.Sqrt (0.08 / Math.Max (1, radius * size));
				int count = Math.Max (1, (int) Math.Ceiling (angle / step));
				bool isCircle = angle > 6;
				return [..
					Enumerable.Range (0, isCircle ? count : count + 1)
					.Select (i => start + i * angle / count)
					.Select (a => new PointD (radius * Math.Cos (a), radius * Math.Sin (a)))];
			}
		}
	}

	#region Tiles that consist of squares

	private static readonly PointI[][] versailles_pieces = [
		CreateBlock (3, 2),
		CreateBlock (2, 3),
		CreateBlock (2, 2),
		CreateBlock (2, 1),
		CreateBlock (1, 2),
		CreateBlock (1, 1),
	];

	private static readonly PointI[][] tetrominoes = CreateOrientations (
		"####",
		"##/##",
		"###/.#.",
		"###/#..",
		"##./.##");

	private static readonly PointI[][] pentominoes = CreateOrientations (
		".##/##./.#.",
		"#####",
		"####/#...",
		"##../.###",
		"###/##.",
		"###/.#./.#.",
		"#.#/###",
		"#../#../###",
		"#../##./.##",
		".#./###/.#.",
		"####/.#..",
		"##./.#./.##");

	private static PointI[] CreateBlock (int width, int height)
		=> [.. Enumerable.Range (0, width * height).Select (i => new PointI (i % width, i / width))];

	/// <summary>
	/// Reads the shapes, and adds the rotated and mirrored versions.
	/// </summary>
	private static PointI[][] CreateOrientations (params string[] shapes)
	{
		List<PointI[]> result = [];
		HashSet<string> known = [];

		foreach (string shape in shapes) {

			IEnumerable<PointI> cells =
				shape.Split ('/').SelectMany ((row, y) => row.Select ((character, x) => (character, position: new PointI (x, y))))
				.Where (cell => cell.character == '#')
				.Select (cell => cell.position);

			for (int i = 0; i < 8; i++) {

				cells = i == 4
					? cells.Select (cell => new PointI (-cell.X, cell.Y))
					: cells.Select (cell => new PointI (-cell.Y, cell.X));

				// The first cell in the reading order is the origin.
				PointI[] sorted = [.. cells.OrderBy (cell => cell.Y).ThenBy (cell => cell.X)];
				PointI[] normalized = Array.ConvertAll (sorted, cell => cell - sorted[0]);

				if (known.Add (string.Join (';', normalized)))
					result.Add (normalized);
			}
		}

		return [.. result];
	}

	/// <param name="cellSize">The size of a square in a tile</param>
	/// <param name="period">The number of squares after which the pattern is repeated</param>
	/// <param name="isExact">
	/// Whether each tile must be one of the pieces. Otherwise, the pieces must contain a single square, and
	/// the first piece that fits is used.
	/// </param>
	private static IEnumerable<PointD[]> CreatePolyominoes (Bounds bounds, double cellSize, int period, PointI[][] pieces, bool isExact, int seed)
	{
		List<PointD[]> tiles = [];

		// It is rarely necessary to try many combinations. Another order is faster in these cases.
		for (int attempt = 0; ; attempt++) {

			Random random = new (PolygonMosaic.HashCode (seed, attempt));
			int[] owners = new int[period * period];
			List<PointI[]> placed = [];
			int remainingSteps = 20000;

			if (Fill (random, owners, placed, ref remainingSteps)) {
				tiles.AddRange (placed.Select (cells => Scale (GetOutline (cells), cellSize)));
				break;
			}
		}

		return Repeat (bounds, new (period * cellSize, 0), new (0, period * cellSize), [.. tiles]);

		bool Fill (Random random, int[] owners, List<PointI[]> placed, ref int remainingSteps)
		{
			int free = Array.IndexOf (owners, 0);
			if (free < 0)
				return true;

			if (--remainingSteps < 0)
				return false;

			PointI position = new (free % period, free / period);

			// Pieces that were used less often come first.
			PointI[][] order = [.. pieces.OrderBy (_ => random.Next ())];

			// The large pieces look better, and small pieces fill the gaps.
			if (!isExact)
				order = [.. order.OrderBy (piece => piece.Length == 1 ? 1 : 0)];

			foreach (PointI[] piece in order) {

				PointI[] cells = Array.ConvertAll (piece, cell => cell + position);

				if (cells.Any (cell => owners[GetIndex (cell)] != 0) || cells.Select (GetIndex).Distinct ().Count () != cells.Length)
					continue;

				placed.Add (cells);
				foreach (PointI cell in cells)
					owners[GetIndex (cell)] = placed.Count;

				if (Fill (random, owners, placed, ref remainingSteps))
					return true;

				placed.RemoveAt (placed.Count - 1);
				foreach (PointI cell in cells)
					owners[GetIndex (cell)] = 0;
			}

			return false;
		}

		// The pattern continues on the opposite side.
		int GetIndex (PointI cell)
			=> (cell.Y % period + period) % period * period + (cell.X % period + period) % period;
	}

	/// <summary>
	/// Follows the edges around a group of connected squares without holes.
	/// </summary>
	private static PointD[] GetOutline (PointI[] cells)
	{
		HashSet<PointI> all = [.. cells];
		Dictionary<PointI, PointI> edges = [];

		foreach (PointI cell in cells) {
			PointI topLeft = cell;
			PointI topRight = new (cell.X + 1, cell.Y);
			PointI bottomRight = new (cell.X + 1, cell.Y + 1);
			PointI bottomLeft = new (cell.X, cell.Y + 1);
			if (!all.Contains (new (cell.X, cell.Y - 1))) edges.Add (topLeft, topRight);
			if (!all.Contains (new (cell.X + 1, cell.Y))) edges.Add (topRight, bottomRight);
			if (!all.Contains (new (cell.X, cell.Y + 1))) edges.Add (bottomRight, bottomLeft);
			if (!all.Contains (new (cell.X - 1, cell.Y))) edges.Add (bottomLeft, topLeft);
		}

		List<PointD> outline = [];
		PointI start = edges.Keys.First ();
		PointI current = start;

		do {
			PointI next = edges[current];
			PointI afterNext = edges[next];
			// Only the corners are needed.
			if (afterNext - next != next - current)
				outline.Add ((PointD) next);
			current = next;
		} while (current != start);

		return [.. outline];
	}

	#endregion

	#region Penrose tiling

	/// <summary>
	/// Half of a rhombus. The other half is on the other side of the edge between B and C.
	/// </summary>
	private readonly record struct HalfRhombus (bool IsAcute, PointD A, PointD B, PointD C)
	{
		public PointD[] ToRhombus ()
			=> [A, B, B + C - A, C];
	}

	private static IEnumerable<PointD[]> CreatePenrose (Bounds bounds)
	{
		const double EDGE = 0.8;
		double goldenRatio = (1 + Math.Sqrt (5)) / 2;

		// The pattern is symmetric around its center. A position beside it looks less regular.
		PointD center = new (-3.3, -2.1);

		double radius = 1;
		foreach (double x in new[] { bounds.Left, bounds.Right })
			foreach (double y in new[] { bounds.Top, bounds.Bottom })
				radius = Math.Max (radius, (new PointD (x, y) - center).Magnitude ());

		// Each division reduces the length of the edges by the golden ratio. The large triangles must
		// contain a circle around the center.
		int divisions = 0;
		double length = EDGE;
		while (length * Math.Cos (Math.PI / 10) < radius + 2) {
			length *= goldenRatio;
			divisions++;
		}

		List<HalfRhombus> triangles = [];
		for (int i = 0; i < 10; i++) {
			PointD b = center + FromAngle (36 * i, length);
			PointD c = center + FromAngle (36 * (i + 1), length);
			triangles.Add (i % 2 == 0 ? new HalfRhombus (true, center, c, b) : new HalfRhombus (true, center, b, c));
		}

		for (int i = 0; i < divisions; i++) {

			List<HalfRhombus> smaller = [];

			foreach (HalfRhombus triangle in triangles) {

				(bool isAcute, PointD a, PointD b, PointD c) = triangle;

				if (isAcute) {
					PointD p = Divide (a, b);
					smaller.Add (new (true, c, p, b));
					smaller.Add (new (false, p, c, a));
				} else {
					PointD q = Divide (b, a);
					PointD r = Divide (b, c);
					smaller.Add (new (false, r, c, a));
					smaller.Add (new (false, q, r, b));
					smaller.Add (new (true, r, q, a));
				}
			}

			// Parts outside of the area are not needed.
			triangles = [.. smaller.Where (triangle => bounds.Intersects (triangle.ToRhombus ()))];
		}

		// Both halves create the same rhombus.
		HashSet<(long, long)> known = [];
		foreach (HalfRhombus triangle in triangles) {
			PointD middle = triangle.B + triangle.C;
			if (known.Add (((long) Math.Round (middle.X * 1000), (long) Math.Round (middle.Y * 1000))))
				yield return triangle.ToRhombus ();
		}

		PointD Divide (PointD from, PointD to)
			=> new (from.X + (to.X - from.X) / goldenRatio, from.Y + (to.Y - from.Y) / goldenRatio);
	}

	#endregion

	#region Voronoi cells

	/// <param name="jitter">
	/// The distance between the centers and a regular grid, from 0 to 1
	/// </param>
	private static IEnumerable<PointD[]> CreateVoronoiCells (Bounds bounds, double jitter, int seed)
	{
		// The shape of a cell depends on the neighbors in this distance.
		const int DISTANCE = 2;

		int left = (int) Math.Floor (bounds.Left) - 1;
		int right = (int) Math.Floor (bounds.Right) + 1;
		int top = (int) Math.Floor (bounds.Top) - 1;
		int bottom = (int) Math.Floor (bounds.Bottom) + 1;

		// Each center is needed for all of its neighbors.
		int columns = right - left + 1 + 2 * DISTANCE;
		int rows = bottom - top + 1 + 2 * DISTANCE;
		PointD[] centers = new PointD[columns * rows];
		for (int row = 0; row < rows; row++)
			for (int column = 0; column < columns; column++)
				centers[row * columns + column] = CreateCenter (left - DISTANCE + column, top - DISTANCE + row);

		List<PointD> cell = [];
		List<PointD> buffer = [];

		for (int y = top; y <= bottom; y++) {
			for (int x = left; x <= right; x++) {

				PointD center = GetCenter (x, y);
				cell.Clear ();
				cell.AddRange (Rectangle (x - DISTANCE, y - DISTANCE, 2 * DISTANCE + 1, 2 * DISTANCE + 1));

				for (int offsetY = -DISTANCE; offsetY <= DISTANCE; offsetY++) {
					for (int offsetX = -DISTANCE; offsetX <= DISTANCE; offsetX++) {
						if (offsetX == 0 && offsetY == 0)
							continue;
						KeepCloserPart (cell, center, GetCenter (x + offsetX, y + offsetY), buffer);
						(cell, buffer) = (buffer, cell);
					}
				}

				if (cell.Count >= 3)
					yield return [.. cell];
			}
		}

		PointD GetCenter (int x, int y)
			=> centers[(y - top + DISTANCE) * columns + x - left + DISTANCE];

		PointD CreateCenter (int x, int y)
		{
			Random random = new (PolygonMosaic.HashCode (PolygonMosaic.HashCode (seed, x), y));
			return new (
				x + 0.5 + jitter * (random.NextDouble () - 0.5),
				y + 0.5 + jitter * (random.NextDouble () - 0.5));
		}
	}

	/// <summary>
	/// Removes the part of a convex polygon that is closer to another center.
	/// </summary>
	private static void KeepCloserPart (List<PointD> polygon, PointD center, PointD other, List<PointD> result)
	{
		PointD direction = other - center;
		PointD middle = new ((center.X + other.X) / 2, (center.Y + other.Y) / 2);
		result.Clear ();

		for (int i = 0; i < polygon.Count; i++) {

			PointD start = polygon[i];
			PointD end = polygon[(i + 1) % polygon.Count];
			double startDistance = GetDistance (start);
			double endDistance = GetDistance (end);

			if (startDistance <= 0)
				result.Add (start);

			if (startDistance < 0 != endDistance < 0 && startDistance != endDistance) {
				double position = startDistance / (startDistance - endDistance);
				if (position is > 0 and < 1)
					result.Add (new (start.X + (end.X - start.X) * position, start.Y + (end.Y - start.Y) * position));
			}
		}

		double GetDistance (PointD point)
			=> (point.X - middle.X) * direction.X + (point.Y - middle.Y) * direction.Y;
	}

	/// <summary>
	/// Cuts off the corners of a polygon repeatedly.
	/// </summary>
	private static PointD[] RoundCorners (PointD[] polygon, int repetitions)
	{
		for (int i = 0; i < repetitions; i++) {
			PointD[] previous = polygon;
			polygon = [.. previous.SelectMany ((start, index) => {
				PointD end = previous[(index + 1) % previous.Length];
				return new[] {
					new PointD (0.75 * start.X + 0.25 * end.X, 0.75 * start.Y + 0.25 * end.Y),
					new PointD (0.25 * start.X + 0.75 * end.X, 0.25 * start.Y + 0.75 * end.Y),
				};
			})];
		}
		return polygon;
	}

	#endregion
}
