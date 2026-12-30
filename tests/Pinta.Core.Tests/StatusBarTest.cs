using NUnit.Framework;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class StatusBarTest
{
	[TestCase (800, null, "800")]
	[TestCase (800, LengthUnit.Inch, "8.33")]
	[TestCase (800, LengthUnit.Centimeter, "21.17")]
	[TestCase (0, LengthUnit.Inch, "0.00")]
	[SetCulture ("en-US")]
	public void Lengths (double pixels, LengthUnit? unit, string expected)
	{
		Assert.That (ImageResolution.Default.FormatLength (pixels, unit), Is.EqualTo (expected));
	}

	[TestCase (0.01, -1)]
	[TestCase (0.1, -0.5)]
	[TestCase (1, 0)]
	[TestCase (6, 0.5)]
	[TestCase (36, 1)]
	public void ZoomSlider (double zoom, double position)
	{
		Assert.That (ZoomSliderScale.ToPosition (zoom), Is.EqualTo (position).Within (1e-9));
		Assert.That (ZoomSliderScale.ToZoom (position), Is.EqualTo (zoom).Within (1e-9));
	}

	[Test]
	public void ZoomSliderIsLimited ()
	{
		Assert.That (ZoomSliderScale.ToPosition (0.0001), Is.EqualTo (-1).Within (1e-9));
		Assert.That (ZoomSliderScale.ToPosition (100), Is.EqualTo (1).Within (1e-9));
		Assert.That (ZoomSliderScale.ToZoom (2), Is.EqualTo (ZoomSliderScale.MAXIMUM_ZOOM).Within (1e-9));
	}
}
