using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Draws a line along the inner side of the edge of the selected area.
/// </summary>
public sealed class OutlineSelectionEffect (IServiceProvider services) : SelectionEffect<OutlineSelectionEffect.OutlineSelectionData> (services)
{
	public override string Icon => Resources.Icons.EffectsSelectionOutline;

	public override string Name => Translations.GetString ("Outline Selection");

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		ColorBgra color = Data.Color.ToColorBgra ();
		float start = Data.Distance;
		float end = start + Data.Width;
		float softness = 1 + Data.Softness / 100f * Data.Width;

		RenderRows (source, destination, area, (distances, sourceRow, destinationRow) => {
			for (int i = 0; i < sourceRow.Length; i++) {

				// The distance is measured from the center of the pixel, so half of it can be covered by the line.
				float distance = distances[i];
				float outer = start > 0 ? Math.Clamp ((distance - start) / softness + 0.5f, 0, 1) : distance > 0 ? 1 : 0;
				float inner = Math.Clamp ((end - distance) / softness + 0.5f, 0, 1);

				ColorBgra background = Data.OnlyOutline ? ColorBgra.Transparent : sourceRow[i];
				destinationRow[i] = color.WithOpacity (Math.Min (outer, inner)).DrawnOn (background);
			}
		});
	}

	public sealed class OutlineSelectionData : EffectData
	{
		[Caption ("Width")]
		[MinimumValue (1), MaximumValue (200)]
		public int Width { get; set; } = 4;

		[Caption ("Distance from the Edge")]
		[MinimumValue (0), MaximumValue (200)]
		public int Distance { get; set; } = 0;

		[Caption ("Softness")]
		[MinimumValue (0), MaximumValue (100)]
		public int Softness { get; set; } = 0;

		[Caption ("Color")]
		public Color Color { get; set; } = Color.Black;

		[Caption ("Only Draw the Outline")]
		public bool OnlyOutline { get; set; } = false;
	}
}
