using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Combines the image with a bright and blurred copy, which looks like soft light.
/// </summary>
public sealed class DreamEffect (IServiceProvider services) : OptionsEffect<DreamEffect.DreamData> (services)
{
	public override string Icon => Resources.Icons.EffectsArtisticDream;

	public override string Name => Translations.GetString ("Dream");

	public override string EffectMenuCategory => Translations.GetString ("Artistic");

	public override bool IsTileable => false;

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		GaussianBlur.Render (source, destination, area, Data.Radius, Data.Radius, Threads);

		float strength = Data.Strength / 100f;
		float saturation = 1 + Data.Saturation / 100f;
		float contrast = 1 + Data.Contrast / 100f;

		PixelRows.Render (source, destination, area, Threads, (_, sourceRow, destinationRow) => {
			for (int i = 0; i < sourceRow.Length; i++) {

				ColorBgra color = sourceRow[i].ToStraightAlpha ();
				ColorBgra light = destinationRow[i].ToStraightAlpha ();

				float blue = AddLight (color.B, light.B);
				float green = AddLight (color.G, light.G);
				float red = AddLight (color.R, light.R);
				float gray = 0.114f * blue + 0.587f * green + 0.299f * red;

				destinationRow[i] = ColorBgra.FromBgraClamped (
					gray + (blue - gray) * saturation + 0.5f,
					gray + (green - gray) * saturation + 0.5f,
					gray + (red - gray) * saturation + 0.5f,
					color.A).ToPremultipliedAlpha ();
			}
		});

		// The light makes the image brighter, so the dark parts are made darker again.
		float AddLight (byte value, byte light)
		{
			float result = 255 - (255 - value) * (255 - light * strength) / 255;
			return 255 * MathF.Pow (result / 255, 1 + strength * 0.8f * contrast);
		}
	}

	public sealed class DreamData : EffectData
	{
		[Caption ("Radius")]
		[MinimumValue (1), MaximumValue (200)]
		public int Radius { get; set; } = 20;

		[Caption ("Strength")]
		[MinimumValue (0), MaximumValue (100)]
		public int Strength { get; set; } = 70;

		[Caption ("Contrast")]
		[MinimumValue (-100), MaximumValue (100)]
		public int Contrast { get; set; } = 0;

		[Caption ("Saturation")]
		[MinimumValue (-100), MaximumValue (100)]
		public int Saturation { get; set; } = 20;
	}
}
