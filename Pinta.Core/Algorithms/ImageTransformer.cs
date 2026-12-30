using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Threading.Tasks;
using Cairo;

namespace Pinta.Core;

/// <summary>
/// Applies a transformation to an image with the methods that <see cref="TransformSampling"/> describes.
/// </summary>
public static class ImageTransformer
{
	/// <summary>
	/// The largest number of positions per result pixel in one direction.
	/// </summary>
	private const int MAXIMUM_SAMPLES = 16;

	/// <summary>
	/// The part of the inverse transformation that belongs to one coordinate of the source.
	/// </summary>
	private readonly record struct Axis (double PerX, double PerY, double Offset)
	{
		public double Get (double x, double y) => PerX * x + PerY * y + Offset;
	}

	/// <summary>
	/// Calculates a part of the transformed image. The image is transparent outside of the source.
	/// </summary>
	/// <param name="transform">Converts the coordinates of the source to the coordinates of the result.</param>
	/// <param name="area">The part of the result that is needed.</param>
	/// <returns>A surface with the size of the area.</returns>
	public static ImageSurface Transform (ImageSurface source, Matrix transform, RectangleI area, TransformSampling sampling)
	{
		ImageSurface result = CairoExtensions.CreateImageSurface (Format.Argb32, area.Width, area.Height);

		// Get the coefficients of the transformation.
		PointD origin = transform.TransformPoint (new PointD (0, 0));
		PointD right = transform.TransformPoint (new PointD (1, 0)) - origin;
		PointD down = transform.TransformPoint (new PointD (0, 1)) - origin;

		double determinant = right.X * down.Y - down.X * right.Y;

		// The result is only a line.
		if (Math.Abs (determinant) < 1e-9)
			return result;

		Axis u = new (
			down.Y / determinant,
			-down.X / determinant,
			(down.X * origin.Y - down.Y * origin.X) / determinant);

		Axis v = new (
			-right.Y / determinant,
			right.X / determinant,
			(right.Y * origin.X - right.X * origin.Y) / determinant);

		(int samplesX, int samplesY) = GetSampleCount (u, v, sampling);

		// The pixels are not changed if they are only moved by whole pixels.
		if (IsWholeTranslation (origin, right, down)) {
			sampling = TransformSampling.NearestNeighbor;
			samplesX = samplesY = 1;
		}

		source.Flush ();

		Parallel.For (0, area.Height, row => {
			Span<ColorBgra> resultRow = result.GetPixelData ().Slice (row * area.Width, area.Width);
			ReadOnlySpan<ColorBgra> pixels = source.GetReadOnlyPixelData ();
			TransformRow (pixels, source.Width, source.Height, resultRow, area.X, area.Y + row, u, v, sampling, samplesX, samplesY);
		});

		result.MarkDirty ();

		return result;
	}

	private static bool IsWholeTranslation (PointD origin, PointD right, PointD down)
	{
		const double TOLERANCE = 1e-6;

		return
			Math.Abs (right.X - 1) < TOLERANCE && Math.Abs (right.Y) < TOLERANCE &&
			Math.Abs (down.X) < TOLERANCE && Math.Abs (down.Y - 1) < TOLERANCE &&
			Math.Abs (origin.X - Math.Round (origin.X)) < TOLERANCE &&
			Math.Abs (origin.Y - Math.Round (origin.Y)) < TOLERANCE;
	}

	/// <summary>
	/// Finds out how many positions within a result pixel are needed in each direction.
	/// </summary>
	private static (int X, int Y) GetSampleCount (Axis u, Axis v, TransformSampling sampling)
	{
		// The number of source pixels between two result pixels.
		int x = GetCount (Math.Sqrt (u.PerX * u.PerX + v.PerX * v.PerX));
		int y = GetCount (Math.Sqrt (u.PerY * u.PerY + v.PerY * v.PerY));

		return sampling switch {
			TransformSampling.NearestNeighbor or TransformSampling.Bilinear => (1, 1),
			TransformSampling.NearestNeighborAntialiased => (Math.Max (4, x), Math.Max (4, y)),
			TransformSampling.MultisampleBilinear => (Math.Min (4, Math.Max (x, y)), Math.Min (4, Math.Max (x, y))),
			TransformSampling.Bicubic => (x, y),
			TransformSampling.Anisotropic => (x, y),
			_ => throw new ArgumentOutOfRangeException (nameof (sampling)),
		};

		static int GetCount (double distance)
			=> (int) Math.Clamp (Math.Ceiling (distance - 1e-6), 1, MAXIMUM_SAMPLES);
	}

	private static void TransformRow (
		ReadOnlySpan<ColorBgra> source,
		int width,
		int height,
		Span<ColorBgra> result,
		int left,
		int top,
		Axis u,
		Axis v,
		TransformSampling sampling,
		int samplesX,
		int samplesY)
	{
		// Beyond this distance from the source, the result is transparent.
		double marginU = 2 + Math.Abs (u.PerX) + Math.Abs (u.PerY);
		double marginV = 2 + Math.Abs (v.PerX) + Math.Abs (v.PerY);

		float weight = 1f / (samplesX * samplesY);

		for (int i = 0; i < result.Length; i++) {

			double x = left + i;
			double centerU = u.Get (x + 0.5, top + 0.5);
			double centerV = v.Get (x + 0.5, top + 0.5);

			if (centerU < -marginU || centerV < -marginV || centerU > width + marginU || centerV > height + marginV)
				continue;

			if (sampling == TransformSampling.NearestNeighbor) {

				// The small offset avoids that a rounding error decides between two pixels.
				int pixelU = (int) Math.Floor (centerU + 1e-6);
				int pixelV = (int) Math.Floor (centerV + 1e-6);

				if (pixelU >= 0 && pixelV >= 0 && pixelU < width && pixelV < height)
					result[i] = source[pixelV * width + pixelU];

				continue;
			}

			Vector4 sum = Vector4.Zero;

			for (int sampleY = 0; sampleY < samplesY; sampleY++) {
				for (int sampleX = 0; sampleX < samplesX; sampleX++) {

					double positionX = x + (sampleX + 0.5) / samplesX;
					double positionY = top + (sampleY + 0.5) / samplesY;
					double positionU = u.Get (positionX, positionY);
					double positionV = v.Get (positionX, positionY);

					sum += sampling switch {
						TransformSampling.NearestNeighborAntialiased => GetPixel (source, width, height, (int) Math.Floor (positionU), (int) Math.Floor (positionV)),
						TransformSampling.Bicubic => GetBicubic (source, width, height, positionU, positionV),
						_ => GetBilinear (source, width, height, positionU, positionV),
					};
				}
			}

			result[i] = ToColor (sum * weight);
		}
	}

	private static Vector4 GetBilinear (ReadOnlySpan<ColorBgra> source, int width, int height, double u, double v)
	{
		double floorU = Math.Floor (u - 0.5);
		double floorV = Math.Floor (v - 0.5);
		int x = (int) floorU;
		int y = (int) floorV;
		float fractionU = (float) (u - 0.5 - floorU);
		float fractionV = (float) (v - 0.5 - floorV);

		return Vector4.Lerp (
			Vector4.Lerp (GetPixel (source, width, height, x, y), GetPixel (source, width, height, x + 1, y), fractionU),
			Vector4.Lerp (GetPixel (source, width, height, x, y + 1), GetPixel (source, width, height, x + 1, y + 1), fractionU),
			fractionV);
	}

	private static Vector4 GetBicubic (ReadOnlySpan<ColorBgra> source, int width, int height, double u, double v)
	{
		double floorU = Math.Floor (u - 0.5);
		double floorV = Math.Floor (v - 0.5);
		int x = (int) floorU;
		int y = (int) floorV;
		Vector4 weightsU = GetCubicWeights ((float) (u - 0.5 - floorU));
		Vector4 weightsV = GetCubicWeights ((float) (v - 0.5 - floorV));

		Vector4 sum = Vector4.Zero;

		for (int j = 0; j < 4; j++) {

			int row = y - 1 + j;

			if (row < 0 || row >= height)
				continue;

			sum += weightsV[j] * (
				weightsU.X * GetPixel (source, width, height, x - 1, row) +
				weightsU.Y * GetPixel (source, width, height, x, row) +
				weightsU.Z * GetPixel (source, width, height, x + 1, row) +
				weightsU.W * GetPixel (source, width, height, x + 2, row));
		}

		return sum;
	}

	/// <summary>
	/// The weights of the Catmull-Rom spline for the pixels at the distances -1, 0, 1, and 2.
	/// </summary>
	private static Vector4 GetCubicWeights (float t)
	{
		float t2 = t * t;
		float t3 = t2 * t;

		return new (
			-0.5f * t3 + t2 - 0.5f * t,
			1.5f * t3 - 2.5f * t2 + 1,
			-1.5f * t3 + 2 * t2 + 0.5f * t,
			0.5f * t3 - 0.5f * t2);
	}

	[MethodImpl (MethodImplOptions.AggressiveInlining)]
	private static Vector4 GetPixel (ReadOnlySpan<ColorBgra> source, int width, int height, int x, int y)
	{
		if ((uint) x >= (uint) width || (uint) y >= (uint) height)
			return Vector4.Zero;

		uint pixel = Unsafe.As<ColorBgra, uint> (ref Unsafe.Add (ref MemoryMarshal.GetReference (source), y * width + x));
		Vector128<ushort> channels = Vector128.WidenLower (Vector128.CreateScalar (pixel).AsByte ());
		return Vector128.ConvertToSingle (Vector128.WidenLower (channels).AsInt32 ()).AsVector4 ();
	}

	/// <summary>
	/// Bicubic weights can be negative, so the values have to be limited. The colors are premultiplied.
	/// </summary>
	private static ColorBgra ToColor (Vector4 color)
	{
		float alpha = Math.Clamp (color.W, 0, 255);
		Vector4 limited = Vector4.Clamp (color, Vector4.Zero, new Vector4 (alpha)) + new Vector4 (0.5f);
		return ColorBgra.FromBgra ((byte) limited.X, (byte) limited.Y, (byte) limited.Z, (byte) (alpha + 0.5f));
	}
}
