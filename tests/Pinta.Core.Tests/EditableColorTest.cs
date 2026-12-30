using Cairo;
using NUnit.Framework;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class EditableColorTest
{
	[Test]
	public void HueAndSaturationSurviveBlack ()
	{
		EditableColor color = new EditableColor (Color.Black).WithHsv (hue: 210, saturation: 0.5, value: 0.8);

		EditableColor black = color.WithHsv (value: 0);
		Assert.That (black.Color, Is.EqualTo (Color.Black));
		Assert.That (black.WithHsv (value: 0.8), Is.EqualTo (color));

		// The same applies if black is chosen in another way, for example with the sliders for red, green, and blue.
		Assert.That (color.WithColor (Color.Black).WithHsv (value: 0.8), Is.EqualTo (color));
	}

	[Test]
	public void HueSurvivesGray ()
	{
		EditableColor color = new EditableColor (Color.Black).WithHsv (hue: 210, saturation: 0.5, value: 0.8);
		EditableColor gray = color.WithColor (new Color (0.4, 0.4, 0.4));

		Assert.That (gray.Hsv.Hue, Is.EqualTo (210));
		Assert.That (gray.Hsv.Sat, Is.Zero);
		Assert.That (gray.Hsv.Val, Is.EqualTo (0.4).Within (1e-9));
	}

	[Test]
	public void TransparencyDoesNotChangeTheHue ()
	{
		EditableColor color = new EditableColor (Color.Black).WithHsv (hue: 211.3, saturation: 0.01, value: 0.013);
		EditableColor translucent = color.WithColor (color.Color with { A = 0.2 });

		Assert.That (translucent.Hsv, Is.EqualTo (color.Hsv));
		Assert.That (translucent.Color.A, Is.EqualTo (0.2));
		Assert.That (translucent.WithHsv (value: 1).Color.A, Is.EqualTo (51 / 255.0));
	}

	[Test]
	public void ColorsConsistOfBytes ()
	{
		Color color = new EditableColor (Color.Black).WithHsv (hue: 33, saturation: 0.777, value: 0.333).Color;

		foreach (double part in new[] { color.R, color.G, color.B })
			Assert.That (part * 255, Is.EqualTo (System.Math.Round (part * 255)).Within (1e-9));
	}
}
