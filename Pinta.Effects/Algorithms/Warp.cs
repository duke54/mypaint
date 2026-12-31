/////////////////////////////////////////////////////////////////////////////////
// Paint.NET                                                                   //
// Copyright (C) dotPDN LLC, Rick Brewster, Tom Jackson, and contributors.     //
// Portions Copyright (C) Microsoft Corporation. All Rights Reserved.          //
// See license-pdn.txt for full licensing and attribution details.             //
//                                                                             //
// Ported to Pinta by: Olivier Dufour <olivier.duff@gmail.com>                 //
/////////////////////////////////////////////////////////////////////////////////

using System;
using System.Collections.Generic;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

public static class Warp
{
	public interface IEffectData
	{
		int Quality { get; }
		CenterOffset<double> CenterOffset { get; }
		EdgeBehavior EdgeBehavior { get; }
	}

	public delegate PointD TransformInverter (Settings warpSettings, PointD transform);

	public sealed record Settings (
		PointD centerOffset,
		ColorBgra primaryColor,
		ColorBgra secondaryColor,
		IReadOnlyList<PointD> antiAliasPoints,
		EdgeBehavior edgeBehavior,
		double defaultRadius,
		double defaultRadius2);

	public static Settings CreateSettings (
		IEffectData warpData,
		RectangleI selectionBounds,
		IPaletteService palette)
	{
		int antiAliasSampleCount = warpData.Quality * warpData.Quality;
		double defaultRadius = Math.Min (selectionBounds.Width, selectionBounds.Height) * 0.5;
		IReadOnlyList<PointD> antiAliasPoints = Utility.GetRgssOffsets (antiAliasSampleCount, warpData.Quality);
		PointD centerOffset = new (
			X: selectionBounds.Left + (selectionBounds.Width * (1.0 + warpData.CenterOffset.Horizontal) * 0.5),
			Y: selectionBounds.Top + (selectionBounds.Height * (1.0 + warpData.CenterOffset.Vertical) * 0.5));
		return new (
			centerOffset: centerOffset,
			primaryColor: palette.PrimaryColor.ToColorBgra (),
			secondaryColor: palette.SecondaryColor.ToColorBgra (),
			antiAliasPoints: antiAliasPoints,
			edgeBehavior: warpData.EdgeBehavior,
			defaultRadius: defaultRadius,
			defaultRadius2: defaultRadius * defaultRadius);
	}

	/// <summary>
	/// Draws an area, whose pixels come from different positions of the source image.
	/// </summary>
	/// <param name="transformInverter">
	/// Returns the original position for a position in the result. Both are relative to the center.
	/// </param>
	public static void Render (
		Settings settings,
		TransformInverter transformInverter,
		ImageSurface source,
		ImageSurface destination,
		RectangleI area)
	{
		// The properties of the surface are slow, so they must not be used for each pixel.
		int width = source.Width;
		int height = source.Height;
		ReadOnlySpan<ColorBgra> sourceData = source.GetReadOnlyPixelData ();
		Span<ColorBgra> destinationData = destination.GetPixelData ();

		ReadOnlySpan<PointD> offsets = [.. settings.antiAliasPoints];
		Span<ColorBgra> samples = stackalloc ColorBgra[offsets.Length];

		for (int y = area.Top; y <= area.Bottom; y++) {

			for (int x = area.Left; x <= area.Right; x++) {

				int index = y * width + x;

				for (int i = 0; i < offsets.Length; i++) {

					PointD position = new (
						X: x - settings.centerOffset.X + offsets[i].X,
						Y: y - settings.centerOffset.Y - offsets[i].Y);

					PointD original = transformInverter (settings, position);

					samples[i] = GetSample (
						settings,
						source,
						sourceData,
						width,
						height,
						sourceData[index],
						(float) (original.X + settings.centerOffset.X),
						(float) (original.Y + settings.centerOffset.Y));
				}

				destinationData[index] = ColorBgra.Blend (samples, fallback: ColorBgra.Transparent);
			}
		}
	}

	private static ColorBgra GetSample (
		Settings settings,
		ImageSurface source,
		ReadOnlySpan<ColorBgra> sourceData,
		int width,
		int height,
		ColorBgra originalColor,
		float x,
		float y)
	{
		if (x >= 0 && x <= width - 1 && y >= 0 && y <= height - 1)
			return source.GetBilinearSample (sourceData, width, height, x, y);

		return settings.edgeBehavior switch {
			EdgeBehavior.Clamp => source.GetBilinearSampleClamped (sourceData, width, height, x, y),
			EdgeBehavior.Wrap => source.GetBilinearSampleWrapped (sourceData, width, height, x, y),
			EdgeBehavior.Reflect => source.GetBilinearSampleReflected (sourceData, width, height, x, y),
			EdgeBehavior.Primary => settings.primaryColor,
			EdgeBehavior.Secondary => settings.secondaryColor,
			EdgeBehavior.Transparent => ColorBgra.Transparent,
			EdgeBehavior.Original => originalColor,
			_ => throw new ArgumentException ($"{nameof (settings.edgeBehavior)} is out of range", nameof (settings)),
		};
	}
}
