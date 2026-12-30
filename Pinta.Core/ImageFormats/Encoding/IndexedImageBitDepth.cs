using System;
using System.Linq;

namespace Pinta.Core;

internal static class IndexedImageBitDepth
{
	/// <param name="depths">The bit depths of the file format, in ascending order</param>
	/// <returns>The first bit depth that is sufficient for the palette.</returns>
	public static int GetSmallest (IndexedImage image, ReadOnlySpan<int> depths)
		=> depths.ToArray ().First (depth => image.Palette.Length <= 1 << depth);
}
