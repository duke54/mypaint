using System;
using System.Threading.Tasks;
using Cairo;

namespace Pinta.Core;

/// <summary>
/// Calculates the pixels of a gradient between two points.
/// </summary>
public sealed class GradientRenderer
{
	private const int COLOR_STEPS = 1024;

	/// <summary>
	/// Pixels at hard edges are the average of this number of samples in each direction.
	/// </summary>
	private const int SAMPLES = 4;

	/// <summary>
	/// Distance between the center and the corner of a pixel.
	/// </summary>
	private const double PIXEL_RADIUS = 0.7072;

	private readonly GradientType type;
	private readonly GradientRepeatMode repeat_mode;
	private readonly PointD start;

	/// <summary>
	/// The direction of the gradient, divided by its length.
	/// </summary>
	private readonly PointD direction;
	private readonly double inverse_length;

	public GradientRenderer (
		GradientType type,
		GradientRepeatMode repeatMode,
		PointD start,
		PointD end)
	{
		this.type = type;
		this.start = start;

		// A conical gradient already covers all pixels.
		repeat_mode = type == GradientType.Conical ? GradientRepeatMode.None : repeatMode;

		PointD vector = end - start;
		double length = Math.Sqrt (vector.X * vector.X + vector.Y * vector.Y);

		if (length == 0)
			return;

		inverse_length = 1 / length;
		direction = vector.Scaled (inverse_length);
	}

	private bool IsSpiral
		=> type is GradientType.SpiralClockwise or GradientType.SpiralCounterclockwise;

	/// <returns>A value from 0 (start color) to 1 (end color).</returns>
	public double GetPosition (PointD point)
		=> GetPosition (point.X, point.Y, out _);

	/// <param name="needsSamples">Whether the color can change abruptly inside of the pixel around the given point.</param>
	private double GetPosition (double pointX, double pointY, out bool needsSamples)
	{
		needsSamples = false;

		// If the start and end point are the same, use the end color everywhere.
		if (inverse_length == 0)
			return 1;

		// Coordinates relative to the start, where the end is located at (1, 0).
		double offsetX = (pointX - start.X) * inverse_length;
		double offsetY = (pointY - start.Y) * inverse_length;
		double x = offsetX * direction.X + offsetY * direction.Y;
		double y = offsetY * direction.X - offsetX * direction.Y;

		double pixelRadius = PIXEL_RADIUS * inverse_length;
		double distance = Math.Sqrt (x * x + y * y);

		// The largest possible change of the position between the center and the corner of a pixel.
		double change = pixelRadius;
		double position;

		switch (type) {

			case GradientType.Linear:
				position = x;
				break;

			case GradientType.LinearReflected:
				position = Math.Abs (x);
				break;

			case GradientType.Diamond:
				position = Math.Abs (x) + Math.Abs (y);
				change *= Math.Sqrt (2);
				break;

			case GradientType.Radial:
				position = distance;
				break;

			case GradientType.Conical:
				return Math.Abs (Math.Atan2 (y, x)) / Math.PI;

			case GradientType.SpiralClockwise:
			case GradientType.SpiralCounterclockwise:

				// The y axis points down, so positive angles are clockwise.
				double turn = Math.Atan2 (y, x) / (2 * Math.PI);

				if (type == GradientType.SpiralClockwise)
					turn = -turn;

				turn -= Math.Floor (turn);

				double turnChange = distance <= pixelRadius ? 1 : pixelRadius / (2 * Math.PI * distance);

				// There is an edge between the last and the first turn if the gradient isn't repeated.
				needsSamples = repeat_mode == GradientRepeatMode.None && (turn < turnChange || turn > 1 - turnChange);

				// Two turns are needed for a mirrored gradient. Otherwise, the turns wouldn't fit together.
				int repetitions = repeat_mode == GradientRepeatMode.Reflected ? 2 : 1;

				position = distance + turn * repetitions;
				change += turnChange * repetitions;
				break;

			default:
				throw new InvalidOperationException ($"Unknown gradient type: {type}");
		}

		switch (repeat_mode) {

			case GradientRepeatMode.Wrapped:
				position -= Math.Floor (position);
				needsSamples = position < change || position > 1 - change;
				return position;

			case GradientRepeatMode.Reflected:
				needsSamples = change > 0.25;
				position -= 2 * Math.Floor (position / 2);
				return position > 1 ? 2 - position : position;

			default:
				return Math.Clamp (position, 0, 1);
		}
	}

	/// <summary>
	/// Replaces the pixels of the surface by the gradient.
	/// </summary>
	/// <param name="location">The position of the surface in the image.</param>
	/// <param name="startColor">Color with premultiplied alpha</param>
	/// <param name="endColor">Color with premultiplied alpha</param>
	public void Render (ImageSurface surface, PointI location, ColorBgra startColor, ColorBgra endColor)
	{
		ColorBgra[] colors = CreateColors (startColor, endColor);

		surface.Flush ();

		Parallel.For (0, surface.Height, row => {

			Span<ColorBgra> pixels = surface.GetPixelData ().Slice (row * surface.Width, surface.Width);
			double y = location.Y + row + 0.5;

			for (int column = 0; column < pixels.Length; column++) {

				double x = location.X + column + 0.5;
				double position = GetPosition (x, y, out bool needsSamples);

				pixels[column] =
					needsSamples
					? GetAverageColor (x, y, colors)
					: colors[GetStep (position)];
			}
		});

		surface.MarkDirty ();
	}

	/// <summary>
	/// Changes the transparency of the pixels of the surface.
	/// </summary>
	/// <param name="location">The position of the surface in the image.</param>
	/// <param name="replaceAlpha">
	/// Whether the gradient replaces the alpha values. Otherwise, the existing values are multiplied by the gradient.
	/// </param>
	public void RenderTransparency (ImageSurface surface, PointI location, byte startAlpha, byte endAlpha, bool replaceAlpha)
	{
		ColorBgra[] colors = CreateColors (
			ColorBgra.FromBgra (0, 0, 0, startAlpha),
			ColorBgra.FromBgra (0, 0, 0, endAlpha));

		surface.Flush ();

		Parallel.For (0, surface.Height, row => {

			Span<ColorBgra> pixels = surface.GetPixelData ().Slice (row * surface.Width, surface.Width);
			double y = location.Y + row + 0.5;

			for (int column = 0; column < pixels.Length; column++) {

				double x = location.X + column + 0.5;
				double position = GetPosition (x, y, out bool needsSamples);

				byte alpha = needsSamples ? GetAverageColor (x, y, colors).A : colors[GetStep (position)].A;
				ColorBgra pixel = pixels[column];

				pixels[column] =
					replaceAlpha
					? pixel.NewAlpha (alpha)
					: ColorBgra.FromBgra (
						b: Utility.FastScaleByteByByte (pixel.B, alpha),
						g: Utility.FastScaleByteByByte (pixel.G, alpha),
						r: Utility.FastScaleByteByByte (pixel.R, alpha),
						a: Utility.FastScaleByteByByte (pixel.A, alpha));
			}
		});

		surface.MarkDirty ();
	}

	private ColorBgra GetAverageColor (double centerX, double centerY, ReadOnlySpan<ColorBgra> colors)
	{
		int b = 0;
		int g = 0;
		int r = 0;
		int a = 0;

		for (int row = 0; row < SAMPLES; row++) {
			for (int column = 0; column < SAMPLES; column++) {

				double x = centerX - 0.5 + (column + 0.5) / SAMPLES;
				double y = centerY - 0.5 + (row + 0.5) / SAMPLES;

				ColorBgra color = colors[GetStep (GetPosition (x, y, out _))];

				b += color.B;
				g += color.G;
				r += color.R;
				a += color.A;
			}
		}

		const int COUNT = SAMPLES * SAMPLES;

		return ColorBgra.FromBgra (
			b: (byte) ((b + COUNT / 2) / COUNT),
			g: (byte) ((g + COUNT / 2) / COUNT),
			r: (byte) ((r + COUNT / 2) / COUNT),
			a: (byte) ((a + COUNT / 2) / COUNT));
	}

	private static int GetStep (double position)
		=> (int) (position * COLOR_STEPS + 0.5);

	private static ColorBgra[] CreateColors (ColorBgra start, ColorBgra end)
	{
		ColorBgra[] result = new ColorBgra[COLOR_STEPS + 1];

		for (int i = 0; i <= COLOR_STEPS; i++)
			result[i] = ColorBgra.FromBgra (
				b: Interpolate (start.B, end.B, i),
				g: Interpolate (start.G, end.G, i),
				r: Interpolate (start.R, end.R, i),
				a: Interpolate (start.A, end.A, i));

		return result;
	}

	private static byte Interpolate (byte from, byte to, int step)
		=> (byte) ((from * (COLOR_STEPS - step) + to * step + COLOR_STEPS / 2) / COLOR_STEPS);
}
