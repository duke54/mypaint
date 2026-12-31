using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Makes the image narrower or lower by removing its least important pixels, so that the visible objects keep their shape.
/// </summary>
public sealed class SeamCarvingEffect (IServiceProvider services) : OptionsEffect<SeamCarvingEffect.SeamCarvingData> (services)
{
	public override string Icon => Resources.Icons.EffectsPhotoSeamCarving;

	public override string Name => Translations.GetString ("Seam Carving");

	public override string EffectMenuCategory => Translations.GetString ("Photo");

	public override bool IsTileable => false;

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		int newWidth = Math.Max (1, (int) Math.Round (area.Width * Data.Width / 100d));
		int newHeight = Math.Max (1, (int) Math.Round (area.Height * Data.Height / 100d));

		SeamCarver image = new (source, area);
		image.RemoveColumns (area.Width - newWidth);
		if (newHeight < area.Height) {
			image = image.Transpose ();
			image.RemoveColumns (area.Height - newHeight);
			image = image.Transpose ();
		}

		int left = Data.Centered ? (area.Width - newWidth) / 2 : 0;
		int top = Data.Centered ? (area.Height - newHeight) / 2 : 0;

		PixelRows.Render (source, destination, area, 1, (y, _, destinationRow) => {
			destinationRow.Clear ();
			int row = y - area.Top - top;
			if (row >= 0 && row < newHeight)
				image.GetRow (row).CopyTo (destinationRow[left..]);
		});
	}

	public sealed class SeamCarvingData : EffectData
	{
		[Caption ("Width (Percent)")]
		[MinimumValue (10), MaximumValue (100)]
		public int Width { get; set; } = 80;

		[Caption ("Height (Percent)")]
		[MinimumValue (10), MaximumValue (100)]
		public int Height { get; set; } = 100;

		[Caption ("Center the Result")]
		[Hint ("The free area is transparent. It can be removed with Image > Auto Crop.")]
		public bool Centered { get; set; } = false;
	}
}
