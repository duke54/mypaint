using System;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Uses the brightness as the opacity of the pixels.
/// </summary>
public sealed class GrayToAlphaEffect (IServiceProvider services) : OptionsEffect<GrayToAlphaEffect.GrayToAlphaData> (services)
{
	public override string Icon => Resources.Icons.EffectsObjectGrayToAlpha;

	public override string Name => Translations.GetString ("Switch Gray to Alpha");

	public override string EffectMenuCategory => Translations.GetString ("Object");

	protected override ColorBgra Render (in ColorBgra color)
	{
		// The brightness of the premultiplied color is lower for transparent pixels.
		byte brightness = color.GetIntensityByte ();
		byte opacity = Data.Invert ? (byte) (color.A - Math.Min (brightness, color.A)) : brightness;

		if (Data.UseColor)
			return Data.Color.ToColorBgra ().WithOpacity (opacity);

		ColorBgra straight = color.ToStraightAlpha ();
		return ColorBgra.FromBgra (straight.B, straight.G, straight.R, opacity).ToPremultipliedAlpha ();
	}

	public sealed class GrayToAlphaData : EffectData
	{
		[Caption ("Make White Parts Transparent Instead of Black Ones")]
		public bool Invert { get; set; } = false;

		[Caption ("Draw All Pixels with One Color")]
		public bool UseColor { get; set; } = true;

		[Caption ("Color")]
		public Cairo.Color Color { get; set; } = Cairo.Color.Black;
	}
}
