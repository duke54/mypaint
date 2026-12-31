using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Makes the pixels at the edge of the selected area transparent.
/// </summary>
public sealed class FeatherSelectionEffect (IServiceProvider services) : SelectionEffect<FeatherSelectionEffect.FeatherSelectionData> (services)
{
	public override string Icon => Resources.Icons.EffectsSelectionFeather;

	public override string Name => Translations.GetString ("Feather Selection");

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		float width = Data.Width;
		float strength = Data.Strength / 100f;

		RenderRows (source, destination, area, (distances, sourceRow, destinationRow) => {
			for (int i = 0; i < sourceRow.Length; i++) {
				float opacity = 1 - strength * (1 - SmoothStep (distances[i] / width));
				destinationRow[i] = sourceRow[i].WithOpacity (opacity);
			}
		});
	}

	public sealed class FeatherSelectionData : EffectData
	{
		[Caption ("Width")]
		[MinimumValue (1), MaximumValue (300)]
		public int Width { get; set; } = 15;

		[Caption ("Strength")]
		[MinimumValue (0), MaximumValue (100)]
		public int Strength { get; set; } = 100;
	}
}
