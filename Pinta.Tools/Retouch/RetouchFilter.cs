using System;
using System.Numerics;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// Calculates the content of the layer that appears where the user paints with the Retouch tool.
/// </summary>
/// <param name="Strength">From 0 (no change) to 1</param>
internal sealed record RetouchFilter (RetouchMode Mode, double Strength, ToneRange Range = ToneRange.All)
{
	private const double MAXIMUM_BLUR = 6;
	private const double SHARPEN_RADIUS = 1.2;
	private const float MAXIMUM_SHARPNESS = 2;

	/// <returns>The changed colors of an area. The area must be inside of the image.</returns>
	public ImageSurface Render (ImageSurface source, RectangleI area)
	{
		Vector4[] colors = Mode switch {
			RetouchMode.Blur => Blur (source, area, 0.3 + MAXIMUM_BLUR * Strength),
			RetouchMode.Sharpen => Blur (source, area, SHARPEN_RADIUS),
			_ => [],
		};

		ImageSurface result = CairoExtensions.CreateImageSurface (Format.Argb32, area.Width, area.Height);
		int sourceWidth = source.Width;

		Parallel.For (0, area.Height, row => {

			ReadOnlySpan<ColorBgra> sourceRow = source.GetReadOnlyPixelData ().Slice ((area.Y + row) * sourceWidth + area.X, area.Width);
			Span<ColorBgra> resultRow = result.GetPixelData ().Slice (row * area.Width, area.Width);

			for (int x = 0; x < sourceRow.Length; x++)
				resultRow[x] = Mode switch {
					RetouchMode.Blur => ToColor (colors[row * area.Width + x]),
					RetouchMode.Sharpen => Sharpen (sourceRow[x], colors[row * area.Width + x]),
					RetouchMode.Dodge or RetouchMode.Burn => ChangeLight (sourceRow[x]),
					_ => sourceRow[x],
				};
		});

		result.MarkDirty ();
		return result;
	}

	private ColorBgra Sharpen (ColorBgra original, Vector4 blurred)
	{
		Vector4 color = ToVector (original);
		Vector4 sharpened = color + (color - blurred) * (float) Strength * MAXIMUM_SHARPNESS;

		// The transparency stays the same, and the colors can't be larger than it.
		sharpened.W = original.A;
		return ToColor (Vector4.Clamp (sharpened, Vector4.Zero, new (original.A)));
	}

	private ColorBgra ChangeLight (ColorBgra original)
	{
		if (original.A == 0)
			return original;

		float brightness = (0.114f * original.B + 0.587f * original.G + 0.299f * original.R) / original.A;

		float weight = Range switch {
			ToneRange.Shadows => (1 - brightness) * (1 - brightness),
			ToneRange.Midtones => 4 * brightness * (1 - brightness),
			ToneRange.Highlights => brightness * brightness,
			_ => 1,
		};

		// The exponent keeps black and white, and has the largest effect in between.
		float change = 1 + (float) Strength * weight;
		float exponent = Mode == RetouchMode.Dodge ? 1 / change : change;

		return ColorBgra.FromBgraClamped (GetChannel (original.B), GetChannel (original.G), GetChannel (original.R), original.A);

		float GetChannel (byte value)
			=> original.A * MathF.Pow (Math.Min (1, value / (float) original.A), exponent) + 0.5f;
	}

	/// <summary>
	/// Returns the blurred colors with premultiplied alpha. The colors at the border of the image are continued outside of it.
	/// </summary>
	private static Vector4[] Blur (ImageSurface source, RectangleI area, double deviation)
	{
		int radius = (int) Math.Ceiling (3 * deviation);
		float[] weights = new float[2 * radius + 1];
		float sum = 0;
		for (int i = 0; i < weights.Length; i++)
			sum += weights[i] = (float) Math.Exp (-(i - radius) * (i - radius) / (2 * deviation * deviation));
		for (int i = 0; i < weights.Length; i++)
			weights[i] /= sum;

		int sourceWidth = source.Width;
		int sourceHeight = source.Height;

		// The rows above and below the area are needed for the second step.
		int extendedHeight = area.Height + 2 * radius;
		Vector4[] horizontal = new Vector4[area.Width * extendedHeight];

		Parallel.For (0, extendedHeight, row => {
			int y = Math.Clamp (area.Y + row - radius, 0, sourceHeight - 1);
			ReadOnlySpan<ColorBgra> sourceRow = source.GetReadOnlyPixelData ().Slice (y * sourceWidth, sourceWidth);
			Span<Vector4> colors = new Vector4[area.Width + 2 * radius];
			for (int i = 0; i < colors.Length; i++)
				colors[i] = ToVector (sourceRow[Math.Clamp (area.X + i - radius, 0, sourceWidth - 1)]);

			for (int x = 0; x < area.Width; x++) {
				Vector4 color = Vector4.Zero;
				for (int i = 0; i < weights.Length; i++)
					color += colors[x + i] * weights[i];
				horizontal[row * area.Width + x] = color;
			}
		});

		Vector4[] result = new Vector4[area.Width * area.Height];

		Parallel.For (0, area.Height, row => {
			Span<Vector4> resultRow = result.AsSpan (row * area.Width, area.Width);
			for (int i = 0; i < weights.Length; i++) {
				ReadOnlySpan<Vector4> other = horizontal.AsSpan ((row + i) * area.Width, area.Width);
				for (int x = 0; x < resultRow.Length; x++)
					resultRow[x] += other[x] * weights[i];
			}
		});

		return result;
	}

	internal static Vector4 ToVector (ColorBgra color) => new (color.B, color.G, color.R, color.A);

	internal static ColorBgra ToColor (Vector4 color)
		=> ColorBgra.FromBgraClamped (color.X + 0.5f, color.Y + 0.5f, color.Z + 0.5f, color.W + 0.5f);
}
