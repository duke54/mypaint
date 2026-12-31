using System;
using System.Numerics;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// An image whose parts were moved.
///
/// The positions of the pixels are stored rather than their colors. Therefore, the image does not lose quality when
/// it is changed several times, and it can be restored.
/// </summary>
internal sealed class LiquifyState
{
	/// <summary>
	/// The change of the size in each step, if the strength is 100%
	/// </summary>
	private const float SIZE_STEP = 0.05f;

	/// <summary>
	/// The angle of each step in radians, if the strength is 100%
	/// </summary>
	private const float ANGLE_STEP = 0.07f;

	/// <summary>
	/// The part of the way back in each step, if the strength is 100%
	/// </summary>
	private const float RESTORE_STEP = 0.2f;

	/// <summary>
	/// The distance from the original position that is not visible, in pixels
	/// </summary>
	private const float RESTORED_DISTANCE = 0.05f;

	/// <summary>
	/// The largest movement in one step, as a part of the radius. Larger ones would fold the image.
	/// </summary>
	private const double LARGEST_MOVEMENT = 0.2;

	/// <summary>
	/// For each pixel, the distance to the pixel of the original image that is shown there
	/// </summary>
	private readonly TiledArray<Vector2> offsets;

	public LiquifyState (UserLayer layer, ImageSurface original)
	{
		Layer = layer;
		Original = original;
		offsets = new (original.GetSize ());
	}

	private LiquifyState (LiquifyState other)
	{
		Layer = other.Layer;
		Original = other.Original;
		offsets = other.offsets.Clone ();
	}

	public UserLayer Layer { get; }

	/// <summary>
	/// The image before the first change
	/// </summary>
	public ImageSurface Original { get; }

	/// <summary>
	/// Creates a copy that can be changed on its own.
	/// </summary>
	public LiquifyState Clone () => new (this);

	/// <summary>
	/// Moves the part of the image that is at the start to the end.
	/// </summary>
	/// <returns>The changed area</returns>
	public RectangleI Push (PointD start, PointD end, double radius, double strength)
	{
		int steps = (int) Math.Ceiling (start.Distance (end) / (LARGEST_MOVEMENT * radius));
		RectangleI changed = RectangleI.Zero;

		Vector2 movement = ToVector (end - start) / Math.Max (1, steps);
		for (int i = 0; i < steps; i++) {
			PointD center = start + (end - start).Scaled ((i + 0.5) / steps);
			changed = BrushStroke.Union (changed, Change (center, radius, (position, weight) => -movement * weight * (float) strength));
		}

		return changed;
	}

	/// <summary>
	/// Applies one step of a mode that also has an effect while the mouse pointer stays at the same position.
	/// </summary>
	/// <returns>The changed area</returns>
	public RectangleI Apply (LiquifyMode mode, PointD center, double radius, double strength)
	{
		float amount = (float) strength;

		switch (mode) {
			case LiquifyMode.Grow:
				return Change (center, radius, (position, weight) => -position * weight * amount * SIZE_STEP);

			case LiquifyMode.Shrink:
				return Change (center, radius, (position, weight) => position * weight * amount * SIZE_STEP);

			case LiquifyMode.TwistClockwise:
			case LiquifyMode.TwistCounterclockwise:
				// The pixels come from the opposite direction.
				float angle = amount * (mode == LiquifyMode.TwistClockwise ? -ANGLE_STEP : ANGLE_STEP);
				return Change (center, radius, (position, weight) => {
					(float sin, float cos) = MathF.SinCos (angle * weight);
					return new Vector2 (position.X * cos - position.Y * sin, position.X * sin + position.Y * cos) - position;
				});

			case LiquifyMode.Restore:
				return Change (center, radius, (_, _) => Vector2.Zero, amount * RESTORE_STEP);

			default:
				throw new ArgumentOutOfRangeException (nameof (mode));
		}
	}

	/// <param name="getOffset">
	/// Receives the position relative to the center, and the strength of the brush at this position (0 to 1).
	/// It returns the distance to the position that moves there.
	/// </param>
	/// <param name="restored">The part of the earlier movements that is reversed in the center</param>
	private RectangleI Change (PointD center, double radius, Func<Vector2, float, Vector2> getOffset, float restored = 0)
	{
		RectangleI bounds = Original.GetBounds ();
		int left = (int) Math.Floor (center.X - radius);
		int top = (int) Math.Floor (center.Y - radius);
		int right = (int) Math.Ceiling (center.X + radius);
		int bottom = (int) Math.Ceiling (center.Y + radius);
		RectangleI area = new RectangleI (left, top, right - left + 1, bottom - top + 1).Intersect (bounds);
		if (area.IsEmpty)
			return RectangleI.Zero;

		// The movements stay inside of the brush, except for a part of a pixel.
		int margin = 1 + (int) Math.Ceiling (LARGEST_MOVEMENT * radius);
		RectangleI outer = area.Inflated (margin, margin).Intersect (bounds);
		Vector2[] old = new Vector2[outer.Width * outer.Height];
		offsets.Read (outer, old);
		Vector2[] changed = new Vector2[area.Width * area.Height];

		Vector2 centerPixel = new ((float) (center.X - 0.5), (float) (center.Y - 0.5));
		float inverseSquare = (float) (1 / (radius * radius));

		Parallel.For (0, area.Height, row => {
			for (int column = 0; column < area.Width; column++) {

				Vector2 pixel = new (area.X + column, area.Y + row);
				Vector2 position = pixel - centerPixel;
				float remaining = 1 - position.LengthSquared () * inverseSquare;
				ref Vector2 result = ref changed[row * area.Width + column];

				if (remaining <= 0) {
					result = old[(area.Y + row - outer.Y) * outer.Width + area.X + column - outer.X];
					continue;
				}

				float weight = remaining * remaining;
				Vector2 offset = getOffset (position, weight);
				result = (offset + Sample (pixel + offset)) * (1 - restored * weight);

				// Without a limit, the original position would never be reached.
				if (restored > 0 && result.LengthSquared () < RESTORED_DISTANCE * RESTORED_DISTANCE)
					result = Vector2.Zero;
			}
		});

		offsets.Write (area, changed);
		return area;

		Vector2 Sample (Vector2 position)
		{
			float x = Math.Clamp (position.X - outer.X, 0, outer.Width - 1);
			float y = Math.Clamp (position.Y - outer.Y, 0, outer.Height - 1);
			int column = Math.Min ((int) x, Math.Max (0, outer.Width - 2));
			int row = Math.Min ((int) y, Math.Max (0, outer.Height - 2));
			int nextColumn = Math.Min (column + 1, outer.Width - 1);
			int nextRow = Math.Min (row + 1, outer.Height - 1);

			return Vector2.Lerp (
				Vector2.Lerp (old[row * outer.Width + column], old[row * outer.Width + nextColumn], x - column),
				Vector2.Lerp (old[nextRow * outer.Width + column], old[nextRow * outer.Width + nextColumn], x - column),
				y - row);
		}
	}

	/// <summary>
	/// Draws an area of the changed image.
	/// </summary>
	public void Render (ImageSurface destination, RectangleI area)
	{
		int width = Original.Width;
		int height = Original.Height;

		Parallel.For (area.Top, area.Bottom + 1, y => {

			Vector2[] row = new Vector2[area.Width];
			offsets.Read (new (area.X, y, area.Width, 1), row);

			ReadOnlySpan<ColorBgra> source = Original.GetReadOnlyPixelData ();
			Span<ColorBgra> destinationRow = destination.GetPixelData ().Slice (y * width + area.X, area.Width);

			for (int i = 0; i < row.Length; i++)
				destinationRow[i] = row[i] == Vector2.Zero
					? source[y * width + area.X + i]
					: GetColor (source, width, height, area.X + i + row[i].X, y + row[i].Y);
		});

		destination.MarkDirty ();
	}

	/// <summary>
	/// Returns the color between the pixels with a cubic interpolation, which keeps the image sharp.
	/// </summary>
	private static ColorBgra GetColor (ReadOnlySpan<ColorBgra> source, int width, int height, float x, float y)
	{
		int left = (int) MathF.Floor (x);
		int top = (int) MathF.Floor (y);
		Vector4 weightsX = GetWeights (x - left);
		Vector4 weightsY = GetWeights (y - top);

		Vector4 result = Vector4.Zero;
		for (int j = 0; j < 4; j++) {
			ReadOnlySpan<ColorBgra> row = source.Slice (Math.Clamp (top + j - 1, 0, height - 1) * width, width);
			Vector4 color = Vector4.Zero;
			for (int i = 0; i < 4; i++)
				color += RetouchFilter.ToVector (row[Math.Clamp (left + i - 1, 0, width - 1)]) * weightsX[i];
			result += color * weightsY[j];
		}

		// The interpolation can exceed the range of the colors, which can't be larger than alpha.
		float alpha = Math.Clamp (result.W, 0, 255);
		return RetouchFilter.ToColor (Vector4.Clamp (result, Vector4.Zero, new (alpha)));
	}

	/// <summary>
	/// The weights of four neighbors for a Catmull-Rom spline
	/// </summary>
	private static Vector4 GetWeights (float t)
		=> 0.5f * new Vector4 (
			t * (-1 + t * (2 - t)),
			2 + t * t * (3 * t - 5),
			t * (1 + t * (4 - 3 * t)),
			t * t * (t - 1));

	private static Vector2 ToVector (PointD point) => new ((float) point.X, (float) point.Y);
}
