using System;
using Cairo;

namespace Pinta.Core;

/// <summary>
/// Describes how a tool colors its drawing: with a single color, or with a pattern that has two colors.
/// </summary>
/// <param name="Color">The single color, or the first color of the pattern</param>
/// <param name="PatternBackground">The second color of the pattern</param>
/// <param name="Pattern">The pattern, or null for a single color</param>
public readonly record struct ToolFill (Color Color, Color PatternBackground, HatchPattern? Pattern)
{
	public static implicit operator ToolFill (Color color)
		=> new (color, color, null);

	/// <summary>
	/// Uses the fill for the next drawing operations. The origin of the pattern is always the corner
	/// of the image, so that separate drawings with the same pattern fit together. For this reason,
	/// the context has to use the coordinates of the image.
	/// </summary>
	public void SetAsSource (Context g)
	{
		if (Pattern is not HatchPattern pattern) {
			g.SetSourceColor (Color);
			return;
		}

		using ImageSurface tile = CreateTile (pattern);
		using SurfacePattern repeated = new (tile) {
			Extend = Extend.Repeat,
			Filter = Filter.Nearest,
		};
		g.SetSource (repeated);
	}

	private ImageSurface CreateTile (HatchPattern pattern)
	{
		const int SIZE = HatchPatternExtensions.SIZE;

		ImageSurface tile = CairoExtensions.CreateImageSurface (Format.Argb32, SIZE, SIZE);
		Span<ColorBgra> pixels = tile.GetPixelData ();
		ColorBgra first = Color.ToColorBgra ();
		ColorBgra second = PatternBackground.ToColorBgra ();

		for (int y = 0; y < SIZE; y++)
			for (int x = 0; x < SIZE; x++)
				pixels[y * SIZE + x] = ColorBgra.Lerp (second, first, pattern.GetCoverage (x, y));

		tile.MarkDirty ();
		return tile;
	}
}
