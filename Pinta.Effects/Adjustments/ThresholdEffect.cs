using System;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Divides the pixels into two colors, depending on whether a value is above or below a limit.
/// </summary>
public sealed class ThresholdEffect (IServiceProvider services) : OptionsEffect<ThresholdEffect.ThresholdData> (services)
{
	public override string Icon => Resources.Icons.AdjustmentsThreshold;

	public override string Name => Translations.GetString ("Threshold");

	protected override void Render (ReadOnlySpan<ColorBgra> source, Span<ColorBgra> destination)
	{
		ColorBgra light = Data.LightColor.ToColorBgra ();
		ColorBgra dark = Data.DarkColor.ToColorBgra ();
		ThresholdChannel channel = Data.Channel;
		float limit = Data.Limit;
		float softness = Data.Softness * 1.28f;

		for (int i = 0; i < source.Length; i++) {

			ColorBgra color = source[i].ToStraightAlpha ();
			float value = channel switch {
				ThresholdChannel.Red => color.R,
				ThresholdChannel.Green => color.G,
				ThresholdChannel.Blue => color.B,
				ThresholdChannel.Alpha => color.A,
				_ => color.GetIntensityByte (),
			};

			float share = softness > 0
				? Math.Clamp ((value - limit) / softness / 2 + 0.5f, 0, 1)
				: value >= limit ? 1 : 0;

			ColorBgra result = ColorBgra.Lerp (dark, light, share);

			// The transparency of the layer is kept, unless it is the value that is examined.
			destination[i] = channel == ThresholdChannel.Alpha ? result : result.WithOpacity (color.A);
		}
	}

	public enum ThresholdChannel
	{
		Brightness,
		Red,
		Green,
		Blue,

		[Caption ("Transparency (Alpha)")]
		Alpha,
	}

	public sealed class ThresholdData : EffectData
	{
		[Caption ("Limit")]
		[MinimumValue (0), MaximumValue (255)]
		public int Limit { get; set; } = 128;

		[Caption ("Softness")]
		[MinimumValue (0), MaximumValue (100)]
		public int Softness { get; set; } = 0;

		[Caption ("Examined Value")]
		public ThresholdChannel Channel { get; set; } = ThresholdChannel.Brightness;

		[Caption ("Color Above the Limit")]
		public Cairo.Color LightColor { get; set; } = Cairo.Color.White;

		[Caption ("Color Below the Limit")]
		public Cairo.Color DarkColor { get; set; } = Cairo.Color.Black;
	}
}
