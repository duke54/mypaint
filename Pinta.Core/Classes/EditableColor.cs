using System;
using Cairo;

namespace Pinta.Core;

/// <summary>
/// A color that keeps its hue and saturation while it is edited. For example, the hue of black isn't defined,
/// but it should still be available when the brightness is increased again.
/// </summary>
public sealed record EditableColor
{
	private EditableColor (HsvColor hsv, Color color)
	{
		Hsv = hsv;
		Color = color;
	}

	public EditableColor (Color color)
		: this (color.ToHsv (), color)
	{ }

	public HsvColor Hsv { get; }
	public Color Color { get; }

	/// <param name="hue">0 to 360</param>
	/// <param name="saturation">0 to 1</param>
	/// <param name="value">0 to 1</param>
	public EditableColor WithHsv (double? hue = null, double? saturation = null, double? value = null)
	{
		HsvColor hsv = new (hue ?? Hsv.Hue, saturation ?? Hsv.Sat, value ?? Hsv.Val);
		return new (hsv, RoundToBytes (hsv.ToColor (Color.A)));
	}

	/// <summary>
	/// Changes the color, but keeps the parts of the current color that the new color doesn't define.
	/// </summary>
	public EditableColor WithColor (Color color)
	{
		if (color == Color)
			return this;

		// Only the transparency is different.
		if (color with { A = Color.A } == Color)
			return new (Hsv, color);

		HsvColor hsv = color.ToHsv ();

		if (hsv.Val == 0)
			hsv = new (Hsv.Hue, Hsv.Sat, 0);
		else if (hsv.Sat == 0)
			hsv = new (Hsv.Hue, 0, hsv.Val);

		return new (hsv, color);
	}

	/// <summary>
	/// The color that is displayed should be exactly the color that is drawn, and pixels consist of bytes.
	/// </summary>
	public static Color RoundToBytes (Color color)
		=> new (Round (color.R), Round (color.G), Round (color.B), Round (color.A));

	private static double Round (double value)
		=> Math.Round (Math.Clamp (value, 0, 1) * 255) / 255;
}
