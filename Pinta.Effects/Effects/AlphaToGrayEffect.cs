using System;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Shows the transparency as an opaque gray image, which can be edited and used as a mask.
/// </summary>
public sealed class AlphaToGrayEffect (IServiceProvider services) : OptionsEffect<AlphaToGrayEffect.AlphaToGrayData> (services)
{
	public override string Icon => Resources.Icons.EffectsObjectAlphaToGray;

	public override string Name => Translations.GetString ("Switch Alpha to Gray");

	public override string EffectMenuCategory => Translations.GetString ("Object");

	protected override ColorBgra Render (in ColorBgra color)
	{
		byte gray = Data.Invert ? (byte) (255 - color.A) : color.A;
		return ColorBgra.FromBgr (gray, gray, gray);
	}

	public sealed class AlphaToGrayData : EffectData
	{
		[Caption ("Draw Transparent Parts White")]
		public bool Invert { get; set; } = false;
	}
}
