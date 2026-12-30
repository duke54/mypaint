using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

internal static class SurfaceExtensions
{
	/// <summary>
	/// Extends an area on all sides, without exceeding the bounds of the surface.
	/// </summary>
	public static RectangleI GetSurroundingArea (this ImageSurface surface, RectangleI area, int margin)
		=> area.Inflated (margin, margin).Intersect (surface.GetBounds ());

	/// <summary>
	/// Copies the pixels in an area to the same position on another surface of the same size.
	/// </summary>
	public static void CopyArea (this ImageSurface source, ImageSurface destination, RectangleI area)
	{
		int width = source.Width;
		ReadOnlySpan<ColorBgra> sourceData = source.GetReadOnlyPixelData ();
		Span<ColorBgra> destinationData = destination.GetPixelData ();

		for (int y = area.Top; y <= area.Bottom; y++) {
			int start = y * width + area.Left;
			sourceData.Slice (start, area.Width).CopyTo (destinationData[start..]);
		}
	}
}
