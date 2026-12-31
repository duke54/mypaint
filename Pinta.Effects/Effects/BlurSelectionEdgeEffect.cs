using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Blurs the pixels at the edge of the selected area, so that it fits better to its surroundings.
/// </summary>
public sealed class BlurSelectionEdgeEffect (IServiceProvider services) : SelectionEffect<BlurSelectionEdgeEffect.BlurSelectionEdgeData> (services)
{
	public override string Icon => Resources.Icons.EffectsSelectionBlurEdge;

	public override string Name => Translations.GetString ("Blur Selection Edge");

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		// The pixels outside of the selection are included in the blur, which makes both sides similar.
		using ImageSurface blurred = CairoExtensions.CreateImageSurface (Format.Argb32, source.Width, source.Height);
		GaussianBlur.Render (source, blurred, area, Data.Radius, Data.Radius, Threads);
		blurred.CopyArea (destination, area);

		float width = Data.Width;

		RenderRows (source, destination, area, (distances, sourceRow, destinationRow) => {
			for (int i = 0; i < sourceRow.Length; i++)
				destinationRow[i] = ColorBgra.Lerp (destinationRow[i], sourceRow[i], SmoothStep (distances[i] / width));
		});
	}

	public sealed class BlurSelectionEdgeData : EffectData
	{
		[Caption ("Width of the Edge")]
		[MinimumValue (1), MaximumValue (200)]
		public int Width { get; set; } = 15;

		[Caption ("Blur Radius")]
		[MinimumValue (1), MaximumValue (200)]
		public int Radius { get; set; } = 10;
	}
}
