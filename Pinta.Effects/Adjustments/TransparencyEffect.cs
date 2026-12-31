using System;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Makes the layer or the selected area more or less transparent.
/// </summary>
public sealed class TransparencyEffect (IServiceProvider services) : OptionsEffect<TransparencyEffect.TransparencyData> (services)
{
	public override string Icon => Resources.Icons.AdjustmentsTransparency;

	public override string Name => Translations.GetString ("Transparency");

	protected override ColorBgra Render (in ColorBgra color)
	{
		if (color.A == 0)
			return color;

		float alpha = Data.Mode switch {
			TransparencyMode.Set => 2.55f * Data.Opacity,
			_ => color.A * Data.Opacity / 100f,
		};

		// The colors are premultiplied.
		float scale = alpha / color.A;
		return ColorBgra.FromBgraClamped (
			color.B * scale + 0.5f,
			color.G * scale + 0.5f,
			color.R * scale + 0.5f,
			alpha + 0.5f);
	}

	public enum TransparencyMode
	{
		[Caption ("Reduce the Current Opacity")]
		Multiply,

		[Caption ("Same Opacity for All Visible Pixels")]
		Set,
	}

	public sealed class TransparencyData : EffectData
	{
		[Caption ("Opacity")]
		[MinimumValue (0), MaximumValue (100)]
		public int Opacity { get; set; } = 50;

		[Caption ("Mode")]
		public TransparencyMode Mode { get; set; } = TransparencyMode.Multiply;
	}
}
