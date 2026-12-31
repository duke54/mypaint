using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Lets the image look like a drawing with pastel chalk, with light colors, soft areas and a visible paper.
/// </summary>
public sealed class PastelEffect (IServiceProvider services) : OptionsEffect<PastelEffect.PastelData> (services)
{
	public override string Icon => Resources.Icons.EffectsArtisticPastel;

	public override string Name => Translations.GetString ("Pastel");

	public override string EffectMenuCategory => Translations.GetString ("Artistic");

	public override bool IsTileable => false;

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		int width = source.Width;
		int radius = Data.Smoothness;

		// The most common brightness around each pixel removes small details, but keeps the edges of areas.
		using ImageSurface smooth = CairoExtensions.CreateImageSurface (Format.Argb32, source.Width, source.Height);
		if (radius > 0) {
			ColorBgra[] colors = CircularWindow.GetStraightColors (source);
			ParallelAreas.ForRows (area, Threads, part => CircularWindow.Render (new PercentileWindow (50), radius, colors, source, smooth, part));
		} else {
			source.CopyArea (smooth, area);
		}

		using ImageSurface blurred = CairoExtensions.CreateImageSurface (Format.Argb32, source.Width, source.Height);
		GaussianBlur.Render (smooth, blurred, area, radius + 3, radius + 3, Threads);

		float lightness = Data.Lightness / 100f;
		float outlines = Data.Outlines / 100f * 4;
		float grain = Data.Grain / 100f * 90;

		PixelRows.Render (source, destination, area, Threads, (y, sourceRow, destinationRow) => {

			ReadOnlySpan<ColorBgra> smoothRow = smooth.GetReadOnlyPixelData ().Slice (y * width + area.Left, area.Width);
			ReadOnlySpan<ColorBgra> blurredRow = blurred.GetReadOnlyPixelData ().Slice (y * width + area.Left, area.Width);

			for (int i = 0; i < sourceRow.Length; i++) {

				ColorBgra color = smoothRow[i].ToStraightAlpha ();

				// A pixel that is darker than its surroundings belongs to an outline.
				float edge = Math.Max (0, blurredRow[i].ToStraightAlpha ().GetIntensityByte () - color.GetIntensityByte ()) * outlines;

				// The chalk only covers the higher parts of the paper.
				float paper = (float) PerlinNoise.Compute (new PointD ((area.Left + i) * 0.35, y * 0.35), 2, 0.6, 7) * grain;

				destinationRow[i] = ColorBgra.FromBgraClamped (
					Change (color.B), Change (color.G), Change (color.R),
					sourceRow[i].A).ToPremultipliedAlpha ();

				float Change (byte value)
					=> value + (255 - value) * lightness - edge + paper + 0.5f;
			}
		});
	}

	public sealed class PastelData : EffectData
	{
		[Caption ("Smoothness")]
		[MinimumValue (0), MaximumValue (30)]
		public int Smoothness { get; set; } = 5;

		[Caption ("Lightness")]
		[MinimumValue (0), MaximumValue (100)]
		public int Lightness { get; set; } = 35;

		[Caption ("Outlines")]
		[MinimumValue (0), MaximumValue (100)]
		public int Outlines { get; set; } = 40;

		[Caption ("Grain of the Paper")]
		[MinimumValue (0), MaximumValue (100)]
		public int Grain { get; set; } = 30;
	}
}
