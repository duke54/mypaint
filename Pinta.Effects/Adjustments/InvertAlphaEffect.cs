using System;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Makes transparent areas opaque, and opaque areas transparent.
/// </summary>
public sealed class InvertAlphaEffect : BaseEffect
{
	public InvertAlphaEffect (IServiceProvider _) { }

	public sealed override bool IsTileable => true;

	public override string Icon => Resources.Icons.AdjustmentsInvertColors;

	public override string Name => Translations.GetString ("Invert Alpha");

	public override string AdjustmentMenuKey => "I";

	public override string AdjustmentMenuKeyModifiers => "<Primary><Alt>";

	// Note that the color of fully transparent pixels isn't stored, so these become black.
	protected override ColorBgra Render (in ColorBgra color)
	{
		ColorBgra straight = color.ToStraightAlpha ();
		return ColorBgra.FromBgra (straight.B, straight.G, straight.R, (byte) (255 - color.A)).ToPremultipliedAlpha ();
	}
}
