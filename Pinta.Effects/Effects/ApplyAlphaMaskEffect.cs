using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Makes the layer transparent where another image is dark.
/// </summary>
public sealed class ApplyAlphaMaskEffect (IServiceProvider services) : OptionsEffect<ApplyAlphaMaskEffect.ApplyAlphaMaskData> (services)
{
	public override string Icon => Resources.Icons.EffectsObjectAlphaMask;

	public override string Name => Translations.GetString ("Apply Alpha Mask");

	public override string EffectMenuCategory => Translations.GetString ("Object");

	private ReferenceImages? images;

	public override async Task<bool> Prepare (bool configure)
	{
		SetImages (await ReferenceImages.TryCreateAsync (Workspace, Chrome));
		return images is not null;
	}

	internal void SetImages (ReferenceImages? value)
	{
		images = value;
		if (images is not null)
			Data.Source = images.GetAvailableSource (Data.Source);
	}

	public override void Release () => images = null;

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		if (images?.GetImage (Data.Source) is not ImageSurface mask) {
			source.CopyArea (destination, area);
			return;
		}

		Size maskSize = mask.GetSize ();
		int width = source.Width;
		int height = source.Height;

		PixelRows.Render (source, destination, area, 1, (y, sourceRow, destinationRow) => {

			ReadOnlySpan<ColorBgra> maskData = mask.GetReadOnlyPixelData ();

			for (int i = 0; i < sourceRow.Length; i++) {

				int x = area.Left + i;
				ColorBgra maskColor = GetMaskColor (maskData, x, y);

				byte opacity = Data.Channel switch {
					MaskChannel.Alpha => maskColor.A,
					// The brightness of a transparent pixel is 0.
					_ => maskColor.GetIntensityByte (),
				};

				if (Data.Invert)
					opacity = (byte) (255 - opacity);

				if (Data.KeepTransparency) {
					destinationRow[i] = sourceRow[i].WithOpacity (opacity);
				} else {
					ColorBgra color = sourceRow[i].ToStraightAlpha ();
					destinationRow[i] = ColorBgra.FromBgra (color.B, color.G, color.R, opacity).ToPremultipliedAlpha ();
				}
			}
		});

		ColorBgra GetMaskColor (ReadOnlySpan<ColorBgra> data, int x, int y)
		{
			if (Data.Stretch)
				return data[(int) ((long) y * maskSize.Height / height) * maskSize.Width + (int) ((long) x * maskSize.Width / width)];

			return x < maskSize.Width && y < maskSize.Height ? data[y * maskSize.Width + x] : ColorBgra.Transparent;
		}
	}

	public enum MaskChannel
	{
		Brightness,

		[Caption ("Transparency (Alpha)")]
		Alpha,
	}

	public sealed class ApplyAlphaMaskData : EffectData
	{
		[Caption ("Mask")]
		[Hint ("If the chosen image does not exist, nothing is changed.")]
		public ReferenceImageSource Source { get; set; } = ReferenceImageSource.Clipboard;

		[Caption ("Used Value")]
		public MaskChannel Channel { get; set; } = MaskChannel.Brightness;

		[Caption ("Stretch the Mask to the Size of the Image")]
		public bool Stretch { get; set; } = true;

		[Caption ("Invert the Mask")]
		public bool Invert { get; set; } = false;

		[Caption ("Combine with the Current Transparency")]
		public bool KeepTransparency { get; set; } = true;
	}
}
