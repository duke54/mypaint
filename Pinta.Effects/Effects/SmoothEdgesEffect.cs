using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Removes the visible steps at the edge of an object that was cut out without anti-aliasing.
/// </summary>
public sealed class SmoothEdgesEffect (IServiceProvider services) : OptionsEffect<SmoothEdgesEffect.SmoothEdgesData> (services)
{
	public override string Icon => Resources.Icons.EffectsObjectSmoothEdges;

	public override string Name => Translations.GetString ("Smooth Edges");

	public override string EffectMenuCategory => Translations.GetString ("Object");

	public override bool IsTileable => false;

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		int radius = Data.Radius;

		// The blurred shape has an opacity of 0.5 at the original edge, also at the corners of the steps.
		// A higher contrast makes the edge narrow again.
		RectangleI blurredArea = ObjectShape.AddBorder (area, radius + 1);
		float[] shape = ObjectShape.GetOpacity (source, blurredArea, cutAtCanvasEdge: false, Threads);
		BoxBlur.ApplySmooth (shape, blurredArea.Width, blurredArea.Height, radius, Threads);
		float contrast = 1 + (radius - 1) * (1 - Data.Softness / 100f);
		float inset = Data.Inset / 100f;

		using ImageSurface colors = CairoExtensions.CreateImageSurface (Format.Argb32, source.Width, source.Height);
		GaussianBlur.Render (source, colors, area, radius, radius, Threads);

		int width = source.Width;
		PixelRows.Render (source, destination, area, Threads, (y, sourceRow, destinationRow) => {

			ReadOnlySpan<ColorBgra> colorRow = colors.GetReadOnlyPixelData ().Slice (y * width + area.Left, area.Width);
			ReadOnlySpan<float> shapeRow = shape.AsSpan ((y - blurredArea.Top) * blurredArea.Width + radius + 1, area.Width);

			for (int i = 0; i < sourceRow.Length; i++) {

				float opacity = Math.Clamp ((shapeRow[i] - 0.5f) * contrast + 0.5f - inset, 0, 1);
				ColorBgra original = sourceRow[i];

				// Pixels that are far away from an edge are not changed.
				if (shapeRow[i] > 0.999f || (shapeRow[i] < 0.001f && original.A == 0)) {
					destinationRow[i] = original;
					continue;
				}

				// Pixels that were transparent get the average color of the surrounding ones.
				ColorBgra color = (original.A > 0 ? original : colorRow[i]).ToStraightAlpha ();
				destinationRow[i] = ColorBgra.FromBgra (color.B, color.G, color.R, (byte) (255 * opacity + 0.5f)).ToPremultipliedAlpha ();
			}
		});
	}

	public sealed class SmoothEdgesData : EffectData
	{
		[Caption ("Radius")]
		[MinimumValue (1), MaximumValue (20)]
		public int Radius { get; set; } = 3;

		[Caption ("Softness")]
		[MinimumValue (0), MaximumValue (100)]
		public int Softness { get; set; } = 40;

		[Caption ("Make the Object Smaller")]
		[MinimumValue (0), MaximumValue (50)]
		public int Inset { get; set; } = 0;
	}
}
