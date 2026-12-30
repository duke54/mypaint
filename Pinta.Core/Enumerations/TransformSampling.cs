using System;
using System.Collections.Immutable;

namespace Pinta.Core;

/// <summary>
/// The methods for calculating the pixels of an image that is moved, stretched, or rotated.
/// </summary>
public enum TransformSampling
{
	/// <summary>Uses the closest pixel.</summary>
	NearestNeighbor,

	/// <summary>Uses the average of the closest pixels for several positions within each result pixel.</summary>
	NearestNeighborAntialiased,

	/// <summary>Uses the four closest pixels.</summary>
	Bilinear,

	/// <summary>Like bilinear, but several positions are used if the image is reduced.</summary>
	MultisampleBilinear,

	/// <summary>Uses the sixteen closest pixels, and several positions if the image is reduced.</summary>
	Bicubic,

	/// <summary>Like bilinear, but several positions are used in the direction in which the image is reduced.</summary>
	Anisotropic,
}

public static class TransformSamplingExtensions
{
	/// <summary>
	/// All methods, in the order in which they are offered for selection.
	/// </summary>
	public static ImmutableArray<TransformSampling> All { get; } = [
		TransformSampling.NearestNeighbor,
		TransformSampling.NearestNeighborAntialiased,
		TransformSampling.Bilinear,
		TransformSampling.MultisampleBilinear,
		TransformSampling.Bicubic,
		TransformSampling.Anisotropic,
	];

	public static string GetLabel (this TransformSampling sampling) => sampling switch {
		TransformSampling.NearestNeighbor => Translations.GetString ("Nearest Neighbor"),
		TransformSampling.NearestNeighborAntialiased => Translations.GetString ("Nearest Neighbor (Antialiased)"),
		TransformSampling.Bilinear => Translations.GetString ("Bilinear"),
		TransformSampling.MultisampleBilinear => Translations.GetString ("Multisample Bilinear"),
		TransformSampling.Bicubic => Translations.GetString ("Bicubic"),
		TransformSampling.Anisotropic => Translations.GetString ("Anisotropic"),
		_ => throw new ArgumentOutOfRangeException (nameof (sampling)),
	};
}
