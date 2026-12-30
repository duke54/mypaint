using System;
using Cairo;
using NUnit.Framework;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class LayerBlendingTest
{
	[OneTimeSetUp]
	public void Initialize ()
	{
		Cairo.Module.Initialize ();
	}

	private static readonly ColorBgra gray = ColorBgra.FromBgra (100, 100, 100, 255);

	// The expected values follow from the formulas, with b for the bottom and t for the top color:
	// Additive: b + t; Negation: 255 - |255 - b - t|; Reflect: b² / (255 - t); Glow: t² / (255 - b); Xor: b ^ t
	[TestCase (BlendMode.Additive, 100, 60, 160)]
	[TestCase (BlendMode.Additive, 200, 100, 255)]
	[TestCase (BlendMode.Negation, 100, 60, 160)]
	[TestCase (BlendMode.Negation, 200, 100, 210)]
	[TestCase (BlendMode.Reflect, 100, 155, 100)]
	[TestCase (BlendMode.Reflect, 100, 255, 255)]
	[TestCase (BlendMode.Glow, 155, 100, 100)]
	[TestCase (BlendMode.Glow, 255, 100, 255)]
	[TestCase (BlendMode.Xor, 0b1100_1010, 0b1010_0110, 0b0110_1100)]
	[TestCase (BlendMode.Xor, 100, 255, 155)]
	public void OpaqueColors (BlendMode mode, byte bottom, byte top, byte expected)
	{
		using ImageSurface surface = CreateSurface (new (3, 2), ColorBgra.FromBgra (bottom, bottom, bottom, 255));
		using ImageSurface layer = CreateSurface (new (3, 2), ColorBgra.FromBgra (top, top, top, 255));

		using (Context g = new (surface))
			g.BlendSurface (layer, mode);

		surface.Flush ();
		foreach (ColorBgra pixel in surface.GetReadOnlyPixelData ()) {
			Assert.That (pixel.A, Is.EqualTo (255));
			Assert.That (pixel.B, Is.EqualTo (expected).Within (1));
			Assert.That (pixel.R, Is.EqualTo (expected).Within (1));
		}
	}

	[TestCase (BlendMode.Additive)]
	[TestCase (BlendMode.Glow)]
	[TestCase (BlendMode.Negation)]
	[TestCase (BlendMode.Reflect)]
	[TestCase (BlendMode.Xor)]
	public void TransparentBottomShowsTop (BlendMode mode)
	{
		ColorBgra top = ColorBgra.FromBgra (20, 40, 60, 128);
		using ImageSurface surface = CreateSurface (new (2, 2), ColorBgra.Zero);
		using ImageSurface layer = CreateSurface (new (2, 2), top);

		using (Context g = new (surface))
			g.BlendSurface (layer, mode);

		surface.Flush ();
		foreach (ColorBgra pixel in surface.GetReadOnlyPixelData ())
			Assert.That (pixel, Is.EqualTo (top));
	}

	[Test]
	public void OpacityReducesTheEffect ()
	{
		using ImageSurface surface = CreateSurface (new (1, 1), gray);
		using ImageSurface layer = CreateSurface (new (1, 1), gray);

		using (Context g = new (surface))
			g.BlendSurface (layer, BlendMode.Additive, 0.5);

		surface.Flush ();
		Assert.That (surface.GetReadOnlyPixelData ()[0].G, Is.EqualTo (150).Within (1));
	}

	/// <summary>
	/// Only the pixels inside of the clip region change, and the layer is moved by the transformation.
	/// </summary>
	[Test]
	public void ClipAndTranslation ()
	{
		using ImageSurface surface = CreateSurface (new (6, 1), gray);
		using ImageSurface layer = CreateSurface (new (3, 1), gray);

		using (Context g = new (surface)) {
			g.Rectangle (0, 0, 4, 1);
			g.Clip ();
			g.BlendSurface (layer, new PointD (2, 0), BlendMode.Additive);
		}

		surface.Flush ();
		int[] expected = [100, 100, 200, 200, 100, 100];
		for (int x = 0; x < expected.Length; x++)
			Assert.That (surface.GetReadOnlyPixelData ()[x].R, Is.EqualTo (expected[x]).Within (1), $"Pixel {x}");
	}

	[Test]
	public void EveryModeHasOneNameAndCanBePainted ()
	{
		using ImageSurface surface = CreateSurface (new (2, 2), gray);
		using ImageSurface layer = CreateSurface (new (2, 2), gray);
		using Context g = new (surface);

		foreach (BlendMode mode in Enum.GetValues<BlendMode> ()) {
			Assert.That (UserBlendOps.GetBlendModeByName (UserBlendOps.GetBlendModeName (mode)), Is.EqualTo (mode));
			Assert.DoesNotThrow (() => g.BlendSurface (layer, mode));
		}
	}

	private static ImageSurface CreateSurface (Size size, ColorBgra color)
	{
		ImageSurface result = CairoExtensions.CreateImageSurface (Format.Argb32, size.Width, size.Height);
		result.GetPixelData ().Fill (color);
		result.MarkDirty ();
		return result;
	}
}
