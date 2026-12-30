using System;
using System.Collections.Immutable;

namespace Pinta.Core;

/// <summary>
/// A cube map consists of the six sides of a cube. They are edited as one image, in which the sides
/// are arranged like an unfolded cube:
///
/// <code>
///      +Y                   +Y
///   -X +Z +X -Z    or    -X +Z +X
///      -Y                   -Y
///                           -Z
/// </code>
///
/// Neighboring sides fit together at their edges. This is why the side -Z is upside down in the vertical arrangement.
/// </summary>
internal static class CubeMap
{
	public const int FACE_COUNT = 6;

	/// <summary>
	/// The columns and rows of the sides, in the order of the file: +X, -X, +Y, -Y, +Z, -Z
	/// </summary>
	private static readonly ImmutableArray<PointI> horizontal_positions = [new (2, 1), new (0, 1), new (1, 0), new (1, 2), new (1, 1), new (3, 1)];
	private static readonly ImmutableArray<PointI> vertical_positions = [new (2, 1), new (0, 1), new (1, 0), new (1, 2), new (1, 1), new (1, 3)];

	private const int NEGATIVE_Z = 5;

	/// <returns>The width and height of each side, or null if the image doesn't have the shape of an unfolded cube</returns>
	public static int? GetFaceLength (Size size)
	{
		if (size.Width % 4 == 0 && size.Height == size.Width / 4 * 3)
			return size.Width / 4;

		if (size.Width % 3 == 0 && size.Height == size.Width / 3 * 4)
			return size.Width / 3;

		return null;
	}

	/// <returns>The size of the horizontal arrangement</returns>
	public static Size GetImageSize (int faceLength)
		=> new (4 * faceLength, 3 * faceLength);

	/// <param name="image">The pixels of an image for which <see cref="GetFaceLength"/> returns a length</param>
	public static void GetFace (ReadOnlySpan<ColorBgra> image, Size size, int face, Span<ColorBgra> pixels)
	{
		var (start, length, isRotated) = GetPosition (size, face);

		for (int y = 0; y < length; y++)
			image.Slice (start + y * size.Width, length).CopyTo (pixels[(y * length)..]);

		if (isRotated)
			pixels[..(length * length)].Reverse ();
	}

	/// <param name="image">The pixels of an image for which <see cref="GetFaceLength"/> returns a length</param>
	public static void SetFace (Span<ColorBgra> image, Size size, int face, ReadOnlySpan<ColorBgra> pixels)
	{
		var (start, length, isRotated) = GetPosition (size, face);

		for (int y = 0; y < length; y++) {
			Span<ColorBgra> row = image.Slice (start + y * size.Width, length);
			pixels.Slice ((isRotated ? length - 1 - y : y) * length, length).CopyTo (row);
			if (isRotated)
				row.Reverse ();
		}
	}

	private static (int Start, int Length, bool IsRotated) GetPosition (Size size, int face)
	{
		bool isVertical = size.Height > size.Width;
		int length = isVertical ? size.Width / 3 : size.Width / 4;
		PointI position = (isVertical ? vertical_positions : horizontal_positions)[face];

		return (
			(position.Y * size.Width + position.X) * length,
			length,
			isVertical && face == NEGATIVE_Z);
	}
}
