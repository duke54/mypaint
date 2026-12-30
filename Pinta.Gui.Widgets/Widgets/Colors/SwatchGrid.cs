using System;
using Pinta.Core;

namespace Pinta.Gui.Widgets;

/// <summary>
/// Arranges the colors of a palette in rows.
/// </summary>
internal readonly record struct SwatchGrid (int Columns, int SwatchSize)
{
	/// <summary>
	/// The default palette has one column for each hue.
	/// </summary>
	public const int PALETTE_COLUMNS = 16;

	public int GetRowCount (int colorCount)
		=> (colorCount + Columns - 1) / Columns;

	public RectangleD GetBounds (int index)
		=> new (index % Columns * SwatchSize, index / Columns * SwatchSize, SwatchSize, SwatchSize);

	/// <returns>-1 if there is no color at the position</returns>
	public int GetIndexAt (PointD position, int colorCount)
	{
		int column = (int) Math.Floor (position.X / SwatchSize);
		int row = (int) Math.Floor (position.Y / SwatchSize);

		if (column < 0 || column >= Columns || row < 0)
			return -1;

		int index = row * Columns + column;
		return index < colorCount ? index : -1;
	}
}
