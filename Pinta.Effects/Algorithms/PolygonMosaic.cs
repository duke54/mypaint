using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Draws an image as a mosaic of tiles with any shape.
/// </summary>
internal static class PolygonMosaic
{
	/// <param name="GapWidth">The distance between two tiles, which is filled with the gap color.</param>
	/// <param name="BevelWidth">The width of the edges that look lighter or darker than the tile.</param>
	/// <param name="BevelDepth">The strength of the edges, from 0 to 1.</param>
	/// <param name="LightDirection">The direction of the light source, as seen from the tile.</param>
	/// <param name="UseAverageColor">Whether a tile has the average color of its area, or the color of its center.</param>
	/// <param name="PositionJitter">The largest distance between a tile and the pixels that determine its color.</param>
	/// <param name="LightnessJitter">The largest change of the lightness, from 0 to 1.</param>
	internal sealed record Settings (
		double GapWidth,
		ColorBgra GapColor,
		double BevelWidth = 0,
		double BevelDepth = 0,
		PointD LightDirection = default,
		bool UseAverageColor = false,
		double PositionJitter = 0,
		double LightnessJitter = 0,
		int Seed = 0);

	/// <param name="outlines">
	/// The corners of the tiles, which must cover the area without overlapping.
	/// </param>
	/// <param name="tileSize">The approximate size of the tiles</param>
	public static void Render (
		IEnumerable<PointD[]> outlines,
		double tileSize,
		Settings settings,
		ImageSurface source,
		ImageSurface destination,
		RectangleI area,
		int threads)
	{
		ParallelOptions options = new () { MaxDegreeOfParallelism = threads };

		// The tiles at the edge of the area get their color from pixels outside of the area, too.
		List<Tile> tiles = [];
		foreach (PointD[] outline in outlines) {
			Tile tile = new (outline);
			if (tile.Left < area.Right + 2 && tile.Right > area.Left - 1 && tile.Top < area.Bottom + 2 && tile.Bottom > area.Top - 1)
				tiles.Add (tile);
		}

		Parallel.For (0, tiles.Count, options, i => {
			Random random = new (HashCode (settings.Seed, i));
			tiles[i].Color = GetTileColor (tiles[i], settings, source, random);
		});

		TileIndex index = new (tiles, area, Math.Max (4, tileSize / 2));
		int width = source.Width;

		Parallel.For (area.Top, area.Bottom + 1, options, y => {

			Span<ColorBgra> row = destination.GetPixelData ().Slice (y * width, width);
			Tile? previous = null;

			for (int x = area.Left; x <= area.Right; x++)
				row[x] = GetPixelColor (new PointD (x + 0.5, y + 0.5), index, settings, ref previous);
		});
	}

	private static ColorBgra GetPixelColor (PointD position, TileIndex index, Settings settings, ref Tile? previous)
	{
		double halfGap = settings.GapWidth / 2;

		// The neighbor to the left usually belongs to the same tile.
		if (previous is not null) {
			double distance = previous.GetDistance (position, out int edge);
			if (distance - halfGap >= 0.5)
				return GetShadedColor (previous, distance - halfGap, edge, settings).ToColorBgra ();
		}

		FloatColor sum = default;
		float covered = 0;
		float opacity = 0;

		foreach (Tile tile in index.GetTiles (position)) {

			if (!tile.IsNear (position, 1 + halfGap))
				continue;

			double distance = tile.GetDistance (position, out int edge);

			// Transparent parts of the image have no gaps.
			if (distance > -1 - halfGap)
				opacity = Math.Max (opacity, tile.Color.A);

			// The edges are smooth. Without a gap, the tiles on both sides cover the pixel completely.
			float coverage = (float) Math.Clamp (distance - halfGap + 0.5, 0, 1);

			if (coverage <= 0)
				continue;

			if (distance > 0)
				previous = tile;

			sum += GetShadedColor (tile, distance - halfGap, edge, settings) * coverage;
			covered += coverage;

			if (coverage >= 1)
				break;
		}

		if (covered > 1)
			return (sum * (1 / covered)).ToColorBgra ();

		sum += new FloatColor (settings.GapColor) * ((1 - covered) * opacity / 255);
		return sum.ToColorBgra ();
	}

	/// <param name="distance">The distance from the edge of the visible part of the tile</param>
	private static FloatColor GetShadedColor (Tile tile, double distance, int edge, Settings settings)
	{
		if (settings.BevelDepth <= 0 || distance >= settings.BevelWidth)
			return tile.Color;

		PointD normal = tile.GetNormal (edge);
		double light = normal.X * settings.LightDirection.X + normal.Y * settings.LightDirection.Y;
		double strength = 1 - Math.Max (0, distance) / settings.BevelWidth;

		return tile.Color.Lighten ((float) (light * strength * settings.BevelDepth * 0.7));
	}

	private static FloatColor GetTileColor (Tile tile, Settings settings, ImageSurface source, Random random)
	{
		ReadOnlySpan<ColorBgra> pixels = source.GetReadOnlyPixelData ();
		int width = source.Width;
		int height = source.Height;

		double offsetX = settings.PositionJitter * (2 * random.NextDouble () - 1);
		double offsetY = settings.PositionJitter * (2 * random.NextDouble () - 1);
		float lightness = (float) (settings.LightnessJitter * (2 * random.NextDouble () - 1));

		FloatColor sum = default;
		int count = 0;

		if (settings.UseAverageColor) {

			int left = Math.Max (0, (int) Math.Floor (tile.Left + offsetX));
			int right = Math.Min (width - 1, (int) Math.Ceiling (tile.Right + offsetX));
			int top = Math.Max (0, (int) Math.Floor (tile.Top + offsetY));
			int bottom = Math.Min (height - 1, (int) Math.Ceiling (tile.Bottom + offsetY));

			for (int y = top; y <= bottom; y++) {
				for (int x = left; x <= right; x++) {
					if (!tile.Contains (new PointD (x + 0.5 - offsetX, y + 0.5 - offsetY)))
						continue;
					sum += new FloatColor (pixels[y * width + x]);
					count++;
				}
			}
		}

		if (count == 0) {
			int x = Math.Clamp ((int) Math.Floor (tile.Center.X + offsetX), 0, width - 1);
			int y = Math.Clamp ((int) Math.Floor (tile.Center.Y + offsetY), 0, height - 1);
			sum = new FloatColor (pixels[y * width + x]);
			count = 1;
		}

		return (sum * (1f / count)).Lighten (lightness);
	}

	/// <returns>The direction of a light source in the coordinate system of the image.</returns>
	public static PointD GetLightDirection (DegreesAngle angle)
	{
		double radians = angle.ToRadians ().Radians;
		return new (Math.Cos (radians), -Math.Sin (radians));
	}

	/// <summary>
	/// Combines two numbers to a seed. The result is the same in each session.
	/// </summary>
	public static int HashCode (int a, int b)
	{
		unchecked {
			uint hash = (uint) a * 2654435761u ^ (uint) b * 2246822519u;
			hash ^= hash >> 15;
			hash *= 3266489917u;
			hash ^= hash >> 13;
			hash *= 668265263u;
			hash ^= hash >> 16;
			return (int) hash;
		}
	}

	/// <summary>
	/// A color with premultiplied alpha. The values are between 0 and 255.
	/// </summary>
	private readonly record struct FloatColor (float B, float G, float R, float A)
	{
		public FloatColor (ColorBgra color) : this (color.B, color.G, color.R, color.A) { }

		public static FloatColor operator + (FloatColor a, FloatColor b)
			=> new (a.B + b.B, a.G + b.G, a.R + b.R, a.A + b.A);

		public static FloatColor operator * (FloatColor color, float factor)
			=> new (color.B * factor, color.G * factor, color.R * factor, color.A * factor);

		/// <param name="amount">From -1 (black) to 1 (white)</param>
		public FloatColor Lighten (float amount)
		{
			if (amount == 0)
				return this;

			float target = amount > 0 ? A : 0;
			float strength = Math.Min (1, Math.Abs (amount));

			return new (
				B + (target - B) * strength,
				G + (target - G) * strength,
				R + (target - R) * strength,
				A);
		}

		public ColorBgra ToColorBgra ()
			=> ColorBgra.FromBgraClamped (B + 0.5f, G + 0.5f, R + 0.5f, A + 0.5f);
	}

	private sealed class Tile
	{
		private readonly PointD[] outline;

		/// <summary>
		/// The directions from each corner to the next one, with a length of 1.
		/// </summary>
		private readonly PointD[] directions;
		private readonly double[] lengths;

		/// <summary>
		/// 1 if the inner side is to the left of the directions in the coordinate system of the image, otherwise -1.
		/// </summary>
		private readonly double orientation;

		public Tile (PointD[] outline)
		{
			this.outline = outline;

			directions = new PointD[outline.Length];
			lengths = new double[outline.Length];

			Left = Top = double.MaxValue;
			Right = Bottom = double.MinValue;

			double doubleArea = 0;
			PointD origin = outline[0]; // Avoids a loss of precision
			PointD weighted = PointD.Zero;

			for (int i = 0; i < outline.Length; i++) {

				PointD start = outline[i];
				PointD end = outline[(i + 1) % outline.Length];
				PointD difference = end - start;

				lengths[i] = difference.Magnitude ();
				directions[i] = lengths[i] > 0 ? new PointD (difference.X / lengths[i], difference.Y / lengths[i]) : new PointD (1, 0);

				Left = Math.Min (Left, start.X);
				Right = Math.Max (Right, start.X);
				Top = Math.Min (Top, start.Y);
				Bottom = Math.Max (Bottom, start.Y);

				PointD a = start - origin;
				PointD b = end - origin;
				double cross = a.X * b.Y - a.Y * b.X;
				doubleArea += cross;
				weighted = new (weighted.X + (a.X + b.X) * cross, weighted.Y + (a.Y + b.Y) * cross);
			}

			orientation = doubleArea >= 0 ? 1 : -1;
			Center = Math.Abs (doubleArea) > 1e-9
				? new PointD (origin.X + weighted.X / (3 * doubleArea), origin.Y + weighted.Y / (3 * doubleArea))
				: origin;
		}

		public double Left { get; }
		public double Top { get; }
		public double Right { get; }
		public double Bottom { get; }
		public PointD Center { get; }
		public FloatColor Color { get; set; }

		public bool IsNear (PointD position, double distance)
			=>
				position.X > Left - distance
				&& position.X < Right + distance
				&& position.Y > Top - distance
				&& position.Y < Bottom + distance;

		public bool Contains (PointD position)
		{
			bool inside = false;

			for (int i = 0, j = outline.Length - 1; i < outline.Length; j = i++) {
				PointD a = outline[i];
				PointD b = outline[j];
				if (a.Y > position.Y != b.Y > position.Y && position.X < (b.X - a.X) * (position.Y - a.Y) / (b.Y - a.Y) + a.X)
					inside = !inside;
			}

			return inside;
		}

		/// <returns>The distance from the outline, which is negative outside of the tile.</returns>
		public double GetDistance (PointD position, out int nearestEdge)
		{
			double nearest = double.MaxValue;
			nearestEdge = 0;

			for (int i = 0; i < outline.Length; i++) {

				double x = position.X - outline[i].X;
				double y = position.Y - outline[i].Y;
				double along = Math.Clamp (x * directions[i].X + y * directions[i].Y, 0, lengths[i]);

				x -= along * directions[i].X;
				y -= along * directions[i].Y;

				double squared = x * x + y * y;
				if (squared < nearest) {
					nearest = squared;
					nearestEdge = i;
				}
			}

			double distance = Math.Sqrt (nearest);
			return Contains (position) ? distance : -distance;
		}

		/// <returns>The direction that points away from the tile.</returns>
		public PointD GetNormal (int edge)
			=> new (directions[edge].Y * orientation, -directions[edge].X * orientation);
	}

	/// <summary>
	/// Finds the tiles near a position.
	/// </summary>
	private sealed class TileIndex
	{
		private readonly List<Tile>?[] cells;
		private readonly int columns;
		private readonly int rows;
		private readonly double cell_size;
		private readonly RectangleI area;

		public TileIndex (List<Tile> tiles, RectangleI area, double cellSize)
		{
			this.area = area;
			cell_size = cellSize;
			columns = (int) (area.Width / cellSize) + 1;
			rows = (int) (area.Height / cellSize) + 1;
			cells = new List<Tile>?[columns * rows];

			foreach (Tile tile in tiles) {

				// The edges of a tile cover a part of the neighboring pixels.
				int left = Math.Max (0, (int) Math.Floor ((tile.Left - 1 - area.Left) / cellSize));
				int right = Math.Min (columns - 1, (int) Math.Floor ((tile.Right + 1 - area.Left) / cellSize));
				int top = Math.Max (0, (int) Math.Floor ((tile.Top - 1 - area.Top) / cellSize));
				int bottom = Math.Min (rows - 1, (int) Math.Floor ((tile.Bottom + 1 - area.Top) / cellSize));

				for (int y = top; y <= bottom; y++)
					for (int x = left; x <= right; x++)
						(cells[y * columns + x] ??= []).Add (tile);
			}
		}

		public List<Tile> GetTiles (PointD position)
		{
			int column = (int) ((position.X - area.Left) / cell_size);
			int row = (int) ((position.Y - area.Top) / cell_size);
			return cells[row * columns + column] ?? [];
		}
	}
}
