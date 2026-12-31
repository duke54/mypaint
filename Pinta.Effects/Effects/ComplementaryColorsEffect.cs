using System;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Replaces each color by one that harmonizes with it. The brightness stays the same, in contrast to
/// inverted colors.
/// </summary>
public sealed class ComplementaryColorsEffect (IServiceProvider services) : OptionsEffect<ComplementaryColorsEffect.ComplementaryColorsData> (services)
{
	public override string Icon => Resources.Icons.EffectsColorComplementary;

	public override string Name => Translations.GetString ("Complementary Colors");

	public override string EffectMenuCategory => Translations.GetString ("Color");

	protected override ColorBgra Render (in ColorBgra color)
	{
		HslColor hsl = HslColor.FromStraight (color.ToStraightAlpha ());
		return (hsl with { Hue = HslColor.NormalizeHue (hsl.Hue + GetRotation (Data.Harmony)) })
			.ToStraight (color.A)
			.ToPremultipliedAlpha ();
	}

	private static int GetRotation (ColorHarmony harmony)
		=> harmony switch {
			ColorHarmony.Complementary => 180,
			ColorHarmony.FirstSplitComplementary => 150,
			ColorHarmony.SecondSplitComplementary => 210,
			ColorHarmony.FirstTriadic => 120,
			ColorHarmony.SecondTriadic => 240,
			ColorHarmony.FirstTetradic => 90,
			ColorHarmony.SecondTetradic => 270,
			ColorHarmony.FirstAnalogous => 30,
			_ => 330,
		};

	public enum ColorHarmony
	{
		[Caption ("Complementary Color (180°)")]
		Complementary,

		[Caption ("First Split Complementary Color (150°)")]
		FirstSplitComplementary,

		[Caption ("Second Split Complementary Color (210°)")]
		SecondSplitComplementary,

		[Caption ("First Triadic Color (120°)")]
		FirstTriadic,

		[Caption ("Second Triadic Color (240°)")]
		SecondTriadic,

		[Caption ("First Tetradic Color (90°)")]
		FirstTetradic,

		[Caption ("Second Tetradic Color (270°)")]
		SecondTetradic,

		[Caption ("First Analogous Color (30°)")]
		FirstAnalogous,

		[Caption ("Second Analogous Color (330°)")]
		SecondAnalogous,
	}

	public sealed class ComplementaryColorsData : EffectData
	{
		[Caption ("Harmony")]
		public ColorHarmony Harmony { get; set; } = ColorHarmony.Complementary;
	}
}
