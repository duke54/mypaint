using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Blurs the image with different radiuses for the two directions.
/// </summary>
public sealed class GaussianBlurPlusEffect (IServiceProvider services) : OptionsEffect<GaussianBlurPlusEffect.GaussianBlurPlusData> (services)
{
	public override string Icon => Resources.Icons.EffectsBlursGaussianBlurPlus;

	public override string Name => Translations.GetString ("Gaussian Blur Plus");

	public override string EffectMenuCategory => Translations.GetString ("Blurs");

	public override bool IsTileable => false;

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		GaussianBlur.Render (source, destination, area, Data.HorizontalRadius, Data.VerticalRadius, Threads);

		if (Data.BlurredPart == BlurPart.All)
			return;

		PixelRows.Render (source, destination, area, Threads, (_, sourceRow, destinationRow) => {
			for (int i = 0; i < sourceRow.Length; i++) {

				ColorBgra original = sourceRow[i];
				ColorBgra blurred = destinationRow[i];

				if (Data.BlurredPart == BlurPart.Colors) {
					ColorBgra color = blurred.ToStraightAlpha ();
					destinationRow[i] = ColorBgra.FromBgra (color.B, color.G, color.R, original.A).ToPremultipliedAlpha ();
				} else {
					ColorBgra color = original.ToStraightAlpha ();
					destinationRow[i] = ColorBgra.FromBgra (color.B, color.G, color.R, blurred.A).ToPremultipliedAlpha ();
				}
			}
		});
	}

	public enum BlurPart
	{
		[Caption ("Colors and Transparency")]
		All,

		[Caption ("Only Colors")]
		Colors,

		[Caption ("Only Transparency")]
		Alpha,
	}

	public sealed class GaussianBlurPlusData : EffectData
	{
		[Caption ("Horizontal Radius")]
		[MinimumValue (0), MaximumValue (300)]
		public int HorizontalRadius { get; set; } = 20;

		[Caption ("Vertical Radius")]
		[MinimumValue (0), MaximumValue (300)]
		public int VerticalRadius { get; set; } = 0;

		[Caption ("Blurred Part")]
		public BlurPart BlurredPart { get; set; } = BlurPart.All;
	}
}
