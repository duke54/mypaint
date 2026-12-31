using System;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Removes the colors. The brightness of the result depends on the chosen share of each color channel.
/// </summary>
public sealed class BlackAndWhitePlusEffect (IServiceProvider services) : OptionsEffect<BlackAndWhitePlusEffect.BlackAndWhitePlusData> (services)
{
	public override string Icon => Resources.Icons.AdjustmentsBlackAndWhitePlus;

	public override string Name => Translations.GetString ("Black and White Plus");

	protected override void Render (ReadOnlySpan<ColorBgra> source, Span<ColorBgra> destination)
	{
		float sum = Data.Red + Data.Green + Data.Blue;
		float scale = Data.KeepBrightness && sum > 0 ? 1 / sum : 0.01f;
		float red = Data.Red * scale;
		float green = Data.Green * scale;
		float blue = Data.Blue * scale;

		Cairo.Color tint = Data.Tint;
		float strength = Data.TintStrength / 100f;
		float tintBlue = 1 + strength * ((float) tint.B - 1);
		float tintGreen = 1 + strength * ((float) tint.G - 1);
		float tintRed = 1 + strength * ((float) tint.R - 1);

		for (int i = 0; i < source.Length; i++) {
			// The colors are premultiplied, so the result can't be larger than the alpha value.
			ColorBgra color = source[i];
			float value = Math.Clamp (color.R * red + color.G * green + color.B * blue, 0, color.A);
			destination[i] = ColorBgra.FromBgra (
				(byte) (value * tintBlue + 0.5f),
				(byte) (value * tintGreen + 0.5f),
				(byte) (value * tintRed + 0.5f),
				color.A);
		}
	}

	public sealed class BlackAndWhitePlusData : EffectData
	{
		[Caption ("Red")]
		[MinimumValue (-200), MaximumValue (300)]
		public int Red { get; set; } = 30;

		[Caption ("Green")]
		[MinimumValue (-200), MaximumValue (300)]
		public int Green { get; set; } = 59;

		[Caption ("Blue")]
		[MinimumValue (-200), MaximumValue (300)]
		public int Blue { get; set; } = 11;

		[Caption ("Keep Overall Brightness")]
		public bool KeepBrightness { get; set; } = true;

		[Caption ("Tint")]
		public Cairo.Color Tint { get; set; } = new (1, 0.85, 0.65);

		[Caption ("Tint Strength")]
		[MinimumValue (0), MaximumValue (100)]
		public int TintStrength { get; set; } = 0;
	}
}
