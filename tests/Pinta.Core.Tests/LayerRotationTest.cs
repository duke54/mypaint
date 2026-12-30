using Cairo;
using NUnit.Framework;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class LayerRotationTest
{
	[OneTimeSetUp]
	public void Initialize ()
	{
		Cairo.Module.Initialize ();
	}

	[Test]
	public void Rotate180 ()
	{
		ImageSurface surface = CairoExtensions.CreateImageSurface (Format.Argb32, 3, 2);
		surface.Flush ();

		for (byte i = 0; i < 6; i++)
			surface.GetPixelData ()[i] = ColorBgra.FromBgra (i, i, i, 255);

		surface.MarkDirty ();

		Layer layer = new (surface);
		layer.Rotate180 ();
		layer.Surface.Flush ();

		for (int i = 0; i < 6; i++)
			Assert.That (layer.Surface.GetReadOnlyPixelData ()[i].R, Is.EqualTo (5 - i));
	}
}
