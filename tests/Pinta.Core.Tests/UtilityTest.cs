using NUnit.Framework;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class UtilityTest
{
	[OneTimeSetUp]
	public void Init ()
	{
		Cairo.Module.Initialize ();
	}

	[Test]
	public void ClampToByte_Single_TransparentWithinRange ()
	{
		const float MIN = byte.MinValue;
		const float MAX = byte.MaxValue;
		for (float i = MIN; i <= MAX; i++) {
			byte clamped = Utility.ClampToByte (i);
			float convertedBack = clamped;
			Assert.That (convertedBack, Is.EqualTo (i));
		}
	}

	[TestCase (-1f)]
	[TestCase (-0.1f)]
	[TestCase (float.MinValue)]
	public void ClampToByte_Single_LessThanMinBecomesMin (float n)
	{
		byte clamped = Utility.ClampToByte (n);
		Assert.That (clamped, Is.EqualTo (byte.MinValue));
	}

	[TestCase (256f)]
	[TestCase (255.1f)]
	[TestCase (float.MaxValue)]
	public void ClampToByte_Single_MoreThanMaxBecomesMax (float n)
	{
		byte clamped = Utility.ClampToByte (n);
		Assert.That (clamped, Is.EqualTo (byte.MaxValue));
	}

	[Test]
	public void ClampToByte_Double_TransparentWithinRange ()
	{
		const double MIN = byte.MinValue;
		const double MAX = byte.MaxValue;
		for (double i = MIN; i <= MAX; i++) {
			byte clamped = Utility.ClampToByte (i);
			double convertedBack = clamped;
			Assert.That (convertedBack, Is.EqualTo (i));
		}
	}

	[TestCase (-1d)]
	[TestCase (-0.1d)]
	[TestCase (double.MinValue)]
	public void ClampToByte_Double_LessThanMinBecomesMin (double n)
	{
		byte clamped = Utility.ClampToByte (n);
		Assert.That (clamped, Is.EqualTo (byte.MinValue));
	}

	[TestCase (256d)]
	[TestCase (255.1d)]
	[TestCase (double.MaxValue)]
	public void ClampToByte_Double_MoreThanMaxBecomesMax (double n)
	{
		byte clamped = Utility.ClampToByte (n);
		Assert.That (clamped, Is.EqualTo (byte.MaxValue));
	}

	[Test]
	public void ClampToByte_Int32_TransparentWithinRange ()
	{
		const int MIN = byte.MinValue;
		const int MAX = byte.MaxValue;
		for (int i = MIN; i <= MAX; i++) {
			byte clamped = Utility.ClampToByte (i);
			double convertedBack = clamped;
			Assert.That (convertedBack, Is.EqualTo (i));
		}
	}

	[TestCase (-1)]
	[TestCase (int.MinValue)]
	public void ClampToByte_Int32_LessThanMinBecomesMin (int n)
	{
		byte clamped = Utility.ClampToByte (n);
		Assert.That (clamped, Is.EqualTo (byte.MinValue));
	}

	[TestCase (256)]
	[TestCase (int.MaxValue)]
	public void ClampToByte_Int32_MoreThanMaxBecomesMax (int n)
	{
		byte clamped = Utility.ClampToByte (n);
		Assert.That (clamped, Is.EqualTo (byte.MaxValue));
	}

	[TestCase (0, 0, 20, 10)]
	[TestCase (3, 2, 1, 1)]
	[TestCase (3, 2, 5, 4)]
	[TestCase (19, 9, 1, 1)]
	[TestCase (1, 9, 19, 1)]
	[TestCase (19, 1, 1, 9)]
	[TestCase (10, 5, 10, 5)]
	public void GetObjectBounds (int x, int y, int width, int height)
	{
		RectangleI expected = new (x, y, width, height);
		using Cairo.ImageSurface image = CairoExtensions.CreateImageSurface (Cairo.Format.Argb32, 20, 10);

		// Only the corners differ from the background.
		System.Span<ColorBgra> pixels = image.GetPixelData ();
		pixels[expected.Top * 20 + expected.Right] = ColorBgra.Red;
		pixels[expected.Bottom * 20 + expected.Left] = ColorBgra.Red;
		if (expected.Location != PointI.Zero) {
			pixels[expected.Top * 20 + expected.Left] = ColorBgra.Red;
			pixels[expected.Bottom * 20 + expected.Right] = ColorBgra.Red;
		}
		image.MarkDirty ();

		Assert.That (Utility.GetObjectBounds (image), Is.EqualTo (expected));
	}

	[Test]
	public void GetObjectBounds_EmptyImage ()
	{
		using Cairo.ImageSurface image = CairoExtensions.CreateImageSurface (Cairo.Format.Argb32, 20, 10);
		RectangleI bounds = Utility.GetObjectBounds (image);
		Assert.That ((bounds.Width, bounds.Height), Is.EqualTo ((1, 1)));
	}
}
