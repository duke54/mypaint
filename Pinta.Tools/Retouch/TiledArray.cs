using System;
using System.Threading.Tasks;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// Holds a value for each pixel of an image. Memory is only used for the parts of the image that were changed,
/// because most strokes are much smaller than the image.
/// </summary>
internal sealed class TiledArray<T> where T : unmanaged
{
	private const int TILE_SIZE = 64;

	/// <summary>
	/// Returns the initial values of one row.
	/// </summary>
	public delegate void RowReader (int x, int y, Span<T> row);

	private readonly T[]?[] tiles;
	private readonly bool[] is_shared;
	private readonly int columns;
	private readonly RowReader? read_initial_row;

	/// <param name="readInitialRow">If this is null, all values are zero at the beginning.</param>
	public TiledArray (Size size, RowReader? readInitialRow = null)
	{
		Size = size;
		columns = (size.Width + TILE_SIZE - 1) / TILE_SIZE;
		tiles = new T[]?[columns * ((size.Height + TILE_SIZE - 1) / TILE_SIZE)];
		is_shared = new bool[tiles.Length];
		read_initial_row = readInitialRow;
	}

	private TiledArray (TiledArray<T> other)
	{
		Size = other.Size;
		columns = other.columns;
		tiles = [.. other.tiles];
		is_shared = new bool[tiles.Length];
		read_initial_row = other.read_initial_row;
		Array.Fill (is_shared, true);
		Array.Fill (other.is_shared, true);
	}

	public Size Size { get; }

	/// <summary>
	/// Creates a copy that uses the same memory, until one of the two arrays is changed.
	/// </summary>
	public TiledArray<T> Clone () => new (this);

	/// <summary>
	/// Copies an area of the image, whose values can then be used without any calculation of tiles.
	/// </summary>
	/// <param name="values">Receives the rows of the area.</param>
	public void Read (RectangleI area, Span<T> values)
	{
		for (int y = area.Top; y <= area.Bottom; y++) {

			Span<T> row = values.Slice ((y - area.Top) * area.Width, area.Width);

			for (int x = area.Left; x <= area.Right;) {
				int length = Math.Min (area.Right + 1 - x, TILE_SIZE - x % TILE_SIZE);
				Span<T> part = row.Slice (x - area.Left, length);

				if (tiles[GetTile (x, y)] is T[] tile)
					tile.AsSpan (GetIndex (x, y), length).CopyTo (part);
				else if (read_initial_row is null)
					part.Clear ();
				else
					read_initial_row (x, y, part);

				x += length;
			}
		}
	}

	public void Write (RectangleI area, ReadOnlySpan<T> values)
	{
		for (int y = area.Top; y <= area.Bottom; y++) {

			ReadOnlySpan<T> row = values.Slice ((y - area.Top) * area.Width, area.Width);

			for (int x = area.Left; x <= area.Right;) {
				int length = Math.Min (area.Right + 1 - x, TILE_SIZE - x % TILE_SIZE);
				T[] tile = GetWritableTile (x, y);
				row.Slice (x - area.Left, length).CopyTo (tile.AsSpan (GetIndex (x, y)));
				x += length;
			}
		}
	}

	private int GetTile (int x, int y) => y / TILE_SIZE * columns + x / TILE_SIZE;

	private static int GetIndex (int x, int y) => y % TILE_SIZE * TILE_SIZE + x % TILE_SIZE;

	private T[] GetWritableTile (int x, int y)
	{
		int index = GetTile (x, y);

		if (tiles[index] is not T[] tile) {
			tile = new T[TILE_SIZE * TILE_SIZE];
			RectangleI area = new RectangleI (x - x % TILE_SIZE, y - y % TILE_SIZE, TILE_SIZE, TILE_SIZE).Intersect (new (0, 0, Size.Width, Size.Height));
			if (read_initial_row is not null)
				for (int row = 0; row < area.Height; row++)
					read_initial_row (area.X, area.Y + row, tile.AsSpan (row * TILE_SIZE, area.Width));
		} else if (is_shared[index]) {
			tile = [.. tile];
		}

		is_shared[index] = false;
		return tiles[index] = tile;
	}
}
