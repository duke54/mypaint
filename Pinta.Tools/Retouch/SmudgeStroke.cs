using System;
using System.Numerics;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// Moves the colors of an image, like a finger that is pulled through wet paint.
/// </summary>
internal sealed class SmudgeStroke
{
	/// <summary>
	/// The distance between two positions at which the colors are mixed, as a part of the diameter.
	/// </summary>
	private const double SPACING = 0.06;

	// Colors with more precision than the image. Otherwise, small changes would disappear because of the rounding.
	private readonly TiledArray<Vector4> colors;

	/// <summary>
	/// The colors on the finger. The rows and columns belong to the pixels of the tip.
	/// </summary>
	private readonly Vector4[] paint;
	private readonly float[] tip;
	private readonly int size;
	private readonly float strength;
	private readonly DabPath path;

	/// <param name="hardness">The part of the radius that has the full effect, from 0 to 1</param>
	/// <param name="strength">From 0 (the paint stays where it is) to 1 (the paint of the first position is never mixed)</param>
	public SmudgeStroke (ImageSurface original, PointD start, double diameter, double hardness, double strength)
	{
		int width = original.Width;
		colors = new (original.GetSize (), (x, y, row) => {
			ReadOnlySpan<ColorBgra> source = original.GetReadOnlyPixelData ().Slice (y * width + x, row.Length);
			for (int i = 0; i < row.Length; i++)
				row[i] = RetouchFilter.ToVector (source[i]);
		});

		// Less than one step would have no effect at all.
		this.strength = (float) strength;
		size = (int) Math.Ceiling (diameter) + 2;
		tip = CreateTip (size, diameter / 2, hardness);
		path = new (start, Math.Max (1, diameter * SPACING));
		paint = new Vector4[size * size];

		// At the beginning, the finger has the colors that are below it.
		PointI corner = GetCorner (start);
		RectangleI area = new RectangleI (corner.X, corner.Y, size, size).Intersect (original.GetBounds ());
		if (area.IsEmpty)
			return;

		Vector4[] canvas = new Vector4[area.Width * area.Height];
		colors.Read (area, canvas);
		for (int y = 0; y < size; y++)
			for (int x = 0; x < size; x++) {
				int sourceX = Math.Clamp (corner.X + x, area.Left, area.Right) - area.Left;
				int sourceY = Math.Clamp (corner.Y + y, area.Top, area.Bottom) - area.Top;
				paint[y * size + x] = canvas[sourceY * area.Width + sourceX];
			}
	}

	private static float[] CreateTip (int size, double radius, double hardness)
	{
		float[] result = new float[size * size];
		double center = size / 2d;

		// The edge is at least one pixel wide.
		double fadeEnd = radius + 0.5;
		double fadeStart = Math.Min (radius * hardness, radius - 0.5);

		for (int y = 0; y < size; y++)
			for (int x = 0; x < size; x++) {
				double distance = Math.Sqrt (Math.Pow (x + 0.5 - center, 2) + Math.Pow (y + 0.5 - center, 2));
				double position = Math.Clamp ((fadeEnd - distance) / (fadeEnd - fadeStart), 0, 1);
				result[y * size + x] = (float) (position * position * (3 - 2 * position));
			}

		return result;
	}

	private PointI GetCorner (PointD center)
		=> new ((int) Math.Round (center.X - size / 2d), (int) Math.Round (center.Y - size / 2d));

	/// <summary>
	/// Continues the stroke, and writes the changed colors to an image.
	/// </summary>
	/// <returns>The changed area</returns>
	public RectangleI MoveTo (PointD position, ImageSurface result)
	{
		RectangleI changed = RectangleI.Zero;
		foreach (PointD center in path.MoveTo (position))
			changed = BrushStroke.Union (changed, Mix (center));

		if (changed.IsEmpty)
			return changed;

		int width = result.Width;
		Parallel.For (changed.Top, changed.Bottom + 1, y => {
			Vector4[] row = new Vector4[changed.Width];
			colors.Read (new (changed.X, y, changed.Width, 1), row);
			Span<ColorBgra> data = result.GetPixelData ().Slice (y * width + changed.X, changed.Width);
			for (int x = 0; x < row.Length; x++)
				data[x] = RetouchFilter.ToColor (row[x]);
		});
		result.MarkDirty ();

		return changed;
	}

	private RectangleI Mix (PointD center)
	{
		PointI corner = GetCorner (center);
		RectangleI area = new RectangleI (corner.X, corner.Y, size, size).Intersect (new (0, 0, colors.Size.Width, colors.Size.Height));
		if (area.IsEmpty)
			return RectangleI.Zero;

		Vector4[] canvas = new Vector4[area.Width * area.Height];
		colors.Read (area, canvas);

		for (int y = 0; y < area.Height; y++) {

			int start = (area.Y - corner.Y + y) * size + area.X - corner.X;
			Span<Vector4> canvasRow = canvas.AsSpan (y * area.Width, area.Width);
			Span<Vector4> paintRow = paint.AsSpan (start, area.Width);
			ReadOnlySpan<float> tipRow = tip.AsSpan (start, area.Width);

			for (int x = 0; x < canvasRow.Length; x++) {
				Vector4 mixed = Vector4.Lerp (canvasRow[x], paintRow[x], strength);
				paintRow[x] = mixed;
				canvasRow[x] = Vector4.Lerp (canvasRow[x], mixed, tipRow[x]);
			}
		}

		colors.Write (area, canvas);
		return area;
	}
}
