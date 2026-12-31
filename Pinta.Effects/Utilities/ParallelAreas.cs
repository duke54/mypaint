using System;
using System.Threading.Tasks;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Divides the work of effects that can't be rendered in separate rows from the beginning.
/// </summary>
internal static class ParallelAreas
{
	/// <summary>
	/// Divides an area into parts with a few rows, which are processed at the same time.
	/// </summary>
	public static void ForRows (RectangleI area, int threads, Action<RectangleI> action)
	{
		const int ROWS = 8;

		if (area.IsEmpty)
			return;

		int parts = (area.Height + ROWS - 1) / ROWS;

		Parallel.For (0, parts, new ParallelOptions { MaxDegreeOfParallelism = threads }, part => {
			int top = area.Y + part * ROWS;
			action (new RectangleI (area.X, top, area.Width, Math.Min (ROWS, area.Bottom + 1 - top)));
		});
	}
}
