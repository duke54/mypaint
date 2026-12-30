using System;
using System.Collections.Immutable;

namespace Pinta.Core;

/// <summary>
/// The resampling mode to use when resizing an image.
/// </summary>
public enum ResamplingMode
{
	Bilinear,
	NearestNeighbor,

	/// <summary>
	/// Interpolates between the four nearest pixels, also when the image becomes smaller.
	/// </summary>
	BilinearLowQuality,

	/// <summary>
	/// Uses the Catmull-Rom filter.
	/// </summary>
	Bicubic,

	/// <summary>
	/// Uses the cubic B-spline filter, which does not sharpen the image.
	/// </summary>
	BicubicSmooth,

	/// <summary>
	/// Uses the average of all pixels that become one pixel when the image becomes smaller.
	/// </summary>
	Fant,

	/// <summary>
	/// Uses the Lanczos filter with three lobes.
	/// </summary>
	Lanczos,

	/// <summary>
	/// Chooses a sharp filter that depends on whether the image becomes smaller or larger.
	/// </summary>
	Adaptive,
}

public static class ResamplingModeExtensions
{
	/// <summary>
	/// The modes for resizing an image, in the order in which they are offered.
	/// </summary>
	public static ImmutableArray<ResamplingMode> ResizeModes { get; } = [
		ResamplingMode.Adaptive,
		ResamplingMode.Lanczos,
		ResamplingMode.Bicubic,
		ResamplingMode.BicubicSmooth,
		ResamplingMode.Bilinear,
		ResamplingMode.BilinearLowQuality,
		ResamplingMode.Fant,
		ResamplingMode.NearestNeighbor,
	];

	/// <summary>
	/// Returns a user-facing label for a resampling mode.
	/// </summary>
	public static string GetLabel (this ResamplingMode mode)
	{
		return mode switch {
			ResamplingMode.Bilinear => Translations.GetString ("Bilinear"),
			ResamplingMode.NearestNeighbor => Translations.GetString ("Nearest Neighbor"),
			ResamplingMode.BilinearLowQuality => Translations.GetString ("Bilinear (Low Quality)"),
			ResamplingMode.Bicubic => Translations.GetString ("Bicubic"),
			ResamplingMode.BicubicSmooth => Translations.GetString ("Bicubic (Smooth)"),
			ResamplingMode.Fant => Translations.GetString ("Fant"),
			ResamplingMode.Lanczos => Translations.GetString ("Lanczos"),
			ResamplingMode.Adaptive => Translations.GetString ("Adaptive (Sharp)"),
			_ => throw new ArgumentOutOfRangeException (nameof (mode))
		};
	}

	/// <summary>
	/// Translates a resampling mode to the equivalent Cairo filter.
	/// Only some of the modes have an equivalent. See <see cref="ImageResampler"/> for the other modes.
	/// </summary>
	public static Cairo.Filter ToCairoFilter (this ResamplingMode mode)
	{
		return mode switch {
			ResamplingMode.Bilinear => Cairo.Filter.Bilinear,
			ResamplingMode.NearestNeighbor => Cairo.Filter.Nearest,
			_ => throw new ArgumentOutOfRangeException (nameof (mode))
		};
	}
}
