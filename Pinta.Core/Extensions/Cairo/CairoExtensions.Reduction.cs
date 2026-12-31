using System;
using System.Threading.Tasks;
using Cairo;

namespace Pinta.Core;

partial class CairoExtensions
{
	/// <summary>
	/// The number of pixels in each direction that are used for one pixel of a thumbnail.
	/// </summary>
	private const int THUMBNAIL_SAMPLES = 4;

	/// <summary>
	/// Quickly creates a smaller version of an image for a thumbnail. In contrast to the filters of Cairo,
	/// the time depends on the size of the result, and not on the size of the original image.
	/// </summary>
	/// <param name="factor">The number of pixels in each direction that are combined to one pixel.</param>
	public static ImageSurface CreateReducedSurface (this ImageSurface surface, int factor)
	{
		Size size = GetReducedSize (surface.GetSize (), factor);
		ImageSurface result = CreateImageSurface (Format.Argb32, size.Width, size.Height);
		ReduceSurface (surface, result, factor, surface.GetBounds (), THUMBNAIL_SAMPLES);
		return result;
	}

	/// <summary>
	/// The size of an image after a reduction. The last row and the last column can represent fewer pixels.
	/// </summary>
	public static Size GetReducedSize (Size size, int factor)
		=> new ((size.Width + factor - 1) / factor, (size.Height + factor - 1) / factor);

	/// <summary>
	/// Updates a part of a smaller version of an image. Each pixel of the result is the average color of a square.
	/// </summary>
	/// <param name="result">A surface with the size from <see cref="GetReducedSize"/>.</param>
	/// <param name="factor">The number of pixels in each direction that are combined to one pixel.</param>
	/// <param name="area">The part of the original image that has changed.</param>
	/// <param name="maximumSamples">If this is less than the factor, only some pixels of each square are used.</param>
	public static void ReduceSurface (
		ImageSurface surface,
		ImageSurface result,
		int factor,
		RectangleI area,
		int maximumSamples = int.MaxValue)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan (factor, 1);

		if (result.GetSize () != GetReducedSize (surface.GetSize (), factor))
			throw new ArgumentException ("The result has a wrong size", nameof (result));

		area = area.Intersect (surface.GetBounds ());

		if (area.IsEmpty)
			return;

		int width = surface.Width;
		int height = surface.Height;
		int reducedWidth = result.Width;
		int samples = Math.Min (factor, maximumSamples);

		surface.Flush ();
		result.Flush ();

		Parallel.For (area.Top / factor, area.Bottom / factor + 1, reducedY => {

			ReadOnlySpan<ColorBgra> source = surface.GetReadOnlyPixelData ();
			Span<ColorBgra> row = result.GetPixelData ().Slice (reducedY * reducedWidth, reducedWidth);

			// If the square is at the edge of the image, some of its pixels don't exist.
			int squareHeight = Math.Min (factor, height - reducedY * factor);
			int rows = Math.Min (samples, squareHeight);

			for (int reducedX = area.Left / factor; reducedX <= area.Right / factor; reducedX++) {

				int squareWidth = Math.Min (factor, width - reducedX * factor);
				int columns = Math.Min (samples, squareWidth);

				uint b = 0, g = 0, r = 0, a = 0;

				for (int sampleY = 0; sampleY < rows; sampleY++) {

					int y = reducedY * factor + (2 * sampleY + 1) * squareHeight / (2 * rows);
					ReadOnlySpan<ColorBgra> square = source.Slice (y * width + reducedX * factor, squareWidth);

					for (int sampleX = 0; sampleX < columns; sampleX++) {

						// The colors are premultiplied, so they can be added.
						ColorBgra color = square[(2 * sampleX + 1) * squareWidth / (2 * columns)];
						b += color.B;
						g += color.G;
						r += color.R;
						a += color.A;
					}
				}

				uint count = (uint) (rows * columns);
				uint half = count / 2;

				row[reducedX] = ColorBgra.FromBgra (
					(byte) ((b + half) / count),
					(byte) ((g + half) / count),
					(byte) ((r + half) / count),
					(byte) ((a + half) / count));
			}
		});

		result.MarkDirty ();
	}
}
