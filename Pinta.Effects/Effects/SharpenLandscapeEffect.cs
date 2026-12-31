using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Improves the clarity of photos, by increasing the contrast of both small details and larger parts.
/// </summary>
public sealed class SharpenLandscapeEffect (IServiceProvider services) : OptionsEffect<SharpenLandscapeEffect.SharpenLandscapeData> (services)
{
	public override string Icon => Resources.Icons.EffectsPhotoSharpenLandscape;

	public override string Name => Translations.GetString ("Sharpen Landscape");

	public override string EffectMenuCategory => Translations.GetString ("Photo");

	public override bool IsTileable => false;

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		int width = source.Width;
		using ImageSurface small = CairoExtensions.CreateImageSurface (Format.Argb32, source.Width, source.Height);
		GaussianBlur.Render (source, small, area, Data.DetailRadius, Data.DetailRadius, Threads);
		GaussianBlur.Render (source, destination, area, Data.ClarityRadius, Data.ClarityRadius, Threads);

		float details = Data.Details / 100f;
		float clarity = Data.Clarity / 100f * 0.6f;
		float saturation = Data.Saturation / 100f;

		PixelRows.Render (source, destination, area, Threads, (y, sourceRow, destinationRow) => {

			ReadOnlySpan<ColorBgra> smallRow = small.GetReadOnlyPixelData ().Slice (y * width + area.Left, area.Width);

			for (int i = 0; i < sourceRow.Length; i++) {

				ColorBgra color = sourceRow[i].ToStraightAlpha ();
				float value = color.GetIntensityByte ();
				float detailDifference = value - smallRow[i].ToStraightAlpha ().GetIntensityByte ();
				float clarityDifference = value - destinationRow[i].ToStraightAlpha ().GetIntensityByte ();

				// The very dark and very bright parts would lose their details.
				float middle = 1 - Math.Abs (value / 127.5f - 1);
				float change = detailDifference * details + clarityDifference * clarity * (0.3f + 0.7f * middle);

				// The same change of all channels keeps the hue.
				destinationRow[i] = ColorBgra.FromBgraClamped (
					Change (color.B), Change (color.G), Change (color.R),
					color.A).ToPremultipliedAlpha ();

				float Change (byte channel)
					=> channel + change + (channel - value) * saturation + 0.5f;
			}
		});
	}

	public sealed class SharpenLandscapeData : EffectData
	{
		[Caption ("Sharpness of Details")]
		[MinimumValue (0), MaximumValue (300)]
		public int Details { get; set; } = 60;

		[Caption ("Size of Details")]
		[MinimumValue (1), MaximumValue (10)]
		public int DetailRadius { get; set; } = 2;

		[Caption ("Clarity")]
		[MinimumValue (0), MaximumValue (200)]
		public int Clarity { get; set; } = 60;

		[Caption ("Clarity Radius")]
		[MinimumValue (10), MaximumValue (200)]
		public int ClarityRadius { get; set; } = 60;

		[Caption ("Saturation")]
		[MinimumValue (-50), MaximumValue (100)]
		public int Saturation { get; set; } = 15;
	}
}
