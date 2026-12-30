using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Pinta.Core;

namespace Pinta.Docking;

/// <summary>
/// The position and size of a floating window in the workspace. The position is stored as the distance
/// to the nearest corner, so that a window on the right side stays there if the size of the workspace changes.
/// </summary>
/// <param name="IsRight">Whether the distance is measured from the right side of the workspace.</param>
/// <param name="IsBottom">Whether the distance is measured from the bottom of the workspace.</param>
/// <param name="Size">The size of the window, or an empty size if it is determined by the content.</param>
public readonly record struct WindowPlacement (
	bool IsRight,
	bool IsBottom,
	int OffsetX,
	int OffsetY,
	Size Size)
{
	/// <summary>
	/// Creates the placement for a window at a position in the workspace.
	/// </summary>
	/// <param name="hasFixedSize">Whether the size is determined by the content of the window.</param>
	public static WindowPlacement FromBounds (RectangleI bounds, Size workspace, bool hasFixedSize)
	{
		int distanceRight = workspace.Width - (bounds.X + bounds.Width);
		int distanceBottom = workspace.Height - (bounds.Y + bounds.Height);

		bool isRight = distanceRight < bounds.X;
		bool isBottom = distanceBottom < bounds.Y;

		return new (
			isRight,
			isBottom,
			isRight ? distanceRight : bounds.X,
			isBottom ? distanceBottom : bounds.Y,
			hasFixedSize ? Size.Empty : bounds.Size);
	}

	/// <summary>
	/// Computes the position in the workspace for a window with the given size.
	/// </summary>
	public PointI GetPosition (Size window, Size workspace)
		=> new (
			IsRight ? workspace.Width - window.Width - OffsetX : OffsetX,
			IsBottom ? workspace.Height - window.Height - OffsetY : OffsetY);

	/// <summary>
	/// Reduces the size of a window that is larger than the workspace, and moves it completely into the workspace.
	/// The upper left corner stays visible if this isn't possible, because it contains the title bar.
	/// </summary>
	public static RectangleI Constrain (RectangleI bounds, Size minimumSize, Size workspace)
	{
		int width = Math.Max (minimumSize.Width, Math.Min (bounds.Width, workspace.Width));
		int height = Math.Max (minimumSize.Height, Math.Min (bounds.Height, workspace.Height));

		return new (
			Math.Max (0, Math.Min (bounds.X, workspace.Width - width)),
			Math.Max (0, Math.Min (bounds.Y, workspace.Height - height)),
			width,
			height);
	}

	/// <summary>
	/// Aligns a window that is moved with the edges of the workspace and of the other windows, if it is close to them.
	/// </summary>
	public static PointI Snap (RectangleI bounds, IReadOnlyCollection<RectangleI> otherWindows, Size workspace, int distance)
	{
		// Only windows that are next to the moved window are relevant.
		IEnumerable<RectangleI> horizontalNeighbors = otherWindows.Where (
			other => bounds.Y <= other.Y + other.Height + distance && other.Y <= bounds.Y + bounds.Height + distance);
		IEnumerable<RectangleI> verticalNeighbors = otherWindows.Where (
			other => bounds.X <= other.X + other.Width + distance && other.X <= bounds.X + bounds.Width + distance);

		return new (
			SnapCoordinate (bounds.X, bounds.Width, horizontalNeighbors.Select (other => (other.X, other.Width)), workspace.Width, distance),
			SnapCoordinate (bounds.Y, bounds.Height, verticalNeighbors.Select (other => (other.Y, other.Height)), workspace.Height, distance));
	}

	private static int SnapCoordinate (
		int position,
		int length,
		IEnumerable<(int Position, int Length)> otherWindows,
		int workspaceLength,
		int distance)
	{
		IEnumerable<int> candidates = otherWindows
			.SelectMany (other => (int[]) [
				other.Position,
				other.Position + other.Length,
				other.Position - length,
				other.Position + other.Length - length])
			.Append (0)
			.Append (workspaceLength - length);

		int nearest = candidates.MinBy (candidate => Math.Abs (candidate - position));

		return Math.Abs (nearest - position) <= distance ? nearest : position;
	}

	/// <summary>
	/// Creates the text for the settings file, for example "right top 5 5 230 400".
	/// </summary>
	public string Serialize ()
		=> string.Create (
			CultureInfo.InvariantCulture,
			$"{(IsRight ? "right" : "left")} {(IsBottom ? "bottom" : "top")} {OffsetX} {OffsetY} {Size.Width} {Size.Height}");

	/// <returns>null if the text is not valid</returns>
	public static WindowPlacement? Parse (string text)
	{
		string[] parts = text.Split (' ');

		if (parts.Length != 6 || parts[0] is not ("left" or "right") || parts[1] is not ("top" or "bottom"))
			return null;

		int[] numbers = new int[4];

		for (int i = 0; i < numbers.Length; i++)
			if (!int.TryParse (parts[i + 2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out numbers[i]))
				return null;

		if (numbers[2] < 0 || numbers[3] < 0)
			return null;

		return new (
			parts[0] == "right",
			parts[1] == "bottom",
			numbers[0],
			numbers[1],
			new Size (numbers[2], numbers[3]));
	}
}
