using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// All values that determine which pixels are filled or selected, based on their color.
/// </summary>
internal sealed record FloodRegion
{
	/// <summary>
	/// The pixel with the color that is searched.
	/// </summary>
	public required PointI Origin { get; init; }

	/// <summary>
	/// Whether the pixels have to be connected with the origin.
	/// </summary>
	public required bool IsContiguous { get; init; }

	/// <summary>
	/// The allowed difference between the colors in percent.
	/// </summary>
	public required double Tolerance { get; init; }

	/// <summary>
	/// Whether the colors of the whole image are used instead of the current layer.
	/// </summary>
	public required bool UsesImage { get; init; }

	/// <param name="surface">The layer or the image. See <see cref="UsesImage"/>.</param>
	/// <param name="limit">The area that can be filled, or null for the whole surface.</param>
	/// <param name="area">The smallest area that contains all pixels.</param>
	/// <returns>The pixels that belong to the region.</returns>
	public BitMask FindPixels (ImageSurface surface, RectangleI? limit, out RectangleI area)
	{
		BitMask stencil = new (surface.Width, surface.Height);
		int tolerance = (int) (Tolerance * Tolerance / 100 / 100 * 256);

		using Region limitRegion = CairoExtensions.CreateRegion (limit ?? surface.GetBounds ());

		RectangleD boundingBox;

		if (IsContiguous)
			CairoExtensions.FillStencilFromPoint (surface, stencil, Origin, tolerance, out boundingBox, limitRegion, limit.HasValue);
		else
			CairoExtensions.FillStencilByColor (surface, stencil, surface.GetColorBgra (Origin), tolerance, out boundingBox, limitRegion, limit.HasValue);

		area = boundingBox.ToInt ();
		return stencil;
	}
}
