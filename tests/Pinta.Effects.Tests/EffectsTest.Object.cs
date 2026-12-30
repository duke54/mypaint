using NUnit.Framework;
using Pinta.Core;
using Pinta.Effects.Tests;

namespace Pinta.Effects;

partial class EffectsTest
{
	[Test]
	public void AlignObject1 ()
	{
		AlignObjectEffect effect = new (Utilities.CreateMockServices ());
		effect.Data.Position = AlignPosition.TopLeft;
		Utilities.TestEffect (effect, "alignobject1.png", source_image_name: "alignobjectinput.png");
	}

	[Test]
	public void AlignObject2 ()
	{
		AlignObjectEffect effect = new (Utilities.CreateMockServices ());
		effect.Data.Position = AlignPosition.Center;
		Utilities.TestEffect (effect, "alignobject2.png", source_image_name: "alignobjectinput.png");
	}

	[Test]
	public void AlignObject3 ()
	{
		AlignObjectEffect effect = new (Utilities.CreateMockServices ());
		effect.Data.Position = AlignPosition.BottomRight;
		Utilities.TestEffect (effect, "alignobject3.png", source_image_name: "alignobjectinput.png");
	}

	/// <summary>
	/// An object with 4x6 pixels at the position (3, 5) of an image with 40x30 pixels
	/// </summary>
	[TestCase (AlignPosition.TopLeft, 0, 0)]
	[TestCase (AlignPosition.TopCenter, 18, 0)]
	[TestCase (AlignPosition.TopRight, 36, 0)]
	[TestCase (AlignPosition.CenterLeft, 0, 12)]
	[TestCase (AlignPosition.Center, 18, 12)]
	[TestCase (AlignPosition.CenterRight, 36, 12)]
	[TestCase (AlignPosition.BottomLeft, 0, 24)]
	[TestCase (AlignPosition.BottomCenter, 18, 24)]
	[TestCase (AlignPosition.BottomRight, 36, 24)]
	[TestCase (AlignPosition.Left, 0, 5)]
	[TestCase (AlignPosition.HorizontalCenter, 18, 5)]
	[TestCase (AlignPosition.Right, 36, 5)]
	[TestCase (AlignPosition.Top, 3, 0)]
	[TestCase (AlignPosition.VerticalCenter, 3, 12)]
	[TestCase (AlignPosition.Bottom, 3, 24)]
	public void AlignObject_Positions (AlignPosition position, int x, int y)
	{
		using Cairo.ImageSurface source = CairoExtensions.CreateImageSurface (Cairo.Format.Argb32, 40, 30);
		using Cairo.ImageSurface result = CairoExtensions.CreateImageSurface (Cairo.Format.Argb32, 40, 30);
		Fill (source, new RectangleI (3, 5, 4, 6));

		AlignObjectEffect effect = new (Utilities.CreateMockServices ());
		effect.Data.Position = position;
		effect.Render (source, result, [source.GetBounds ()]);

		using Cairo.ImageSurface expected = CairoExtensions.CreateImageSurface (Cairo.Format.Argb32, 40, 30);
		Fill (expected, new RectangleI (x, y, 4, 6));
		Assert.That (result.GetReadOnlyPixelData ().ToArray (), Is.EqualTo (expected.GetReadOnlyPixelData ().ToArray ()));

		static void Fill (Cairo.ImageSurface surface, RectangleI area)
		{
			for (int row = area.Y; row < area.Y + area.Height; row++)
				surface.GetPixelData ().Slice (row * surface.Width + area.X, area.Width).Fill (ColorBgra.Red);
			surface.MarkDirty ();
		}
	}

	[Test]
	public void Feather1 ()
	{
		FeatherEffect effect = new (Utilities.CreateMockServices ());
		effect.Data.Tolerance = 20;
		effect.Data.Radius = 5;
		effect.Data.FeatherCanvasEdge = true;
		Utilities.TestEffect (effect, "feather1.png");
	}

	[Test]
	public void Feather2 ()
	{
		FeatherEffect effect = new (Utilities.CreateMockServices ());
		effect.Data.Tolerance = 20;
		effect.Data.Radius = 10;
		effect.Data.FeatherCanvasEdge = true;
		Utilities.TestEffect (effect, "feather2.png");
	}

	[Test]
	public void OutlineObject1 ()
	{
		OutlineObjectEffect effect = new (Utilities.CreateMockServices ());
		effect.Data.Radius = 10;
		effect.Data.Tolerance = 130;
		effect.Data.AlphaGradient = true;
		effect.Data.ColorGradient = false;
		effect.Data.OutlineBorder = false;
		effect.Data.FillObjectBackground = false;
		Utilities.TestEffect (effect, "outlineobject1.png", source_image_name: "outlineobjectinput.png");
	}
	[Test]
	public void OutlineObject2 ()
	{
		OutlineObjectEffect effect = new (Utilities.CreateMockServices ());
		effect.Data.Radius = 10;
		effect.Data.Tolerance = 20;
		effect.Data.AlphaGradient = false;
		effect.Data.ColorGradient = true;
		effect.Data.OutlineBorder = true;
		effect.Data.FillObjectBackground = false;
		Utilities.TestEffect (effect, "outlineobject2.png", source_image_name: "outlineobjectinput.png");
	}
	[Test]
	public void OutlineObject3 ()
	{
		OutlineObjectEffect effect = new (Utilities.CreateMockServices ());
		effect.Data.Radius = 10;
		effect.Data.Tolerance = 20;
		effect.Data.AlphaGradient = true;
		effect.Data.ColorGradient = true;
		effect.Data.OutlineBorder = false;
		effect.Data.FillObjectBackground = true;
		Utilities.TestEffect (effect, "outlineobject3.png", source_image_name: "outlineobjectinput.png");
	}
	[Test]
	public void OutlineObject4 ()
	{
		OutlineObjectEffect effect = new (Utilities.CreateMockServices ());
		effect.Data.Radius = 1;
		effect.Data.Tolerance = 20;
		effect.Data.AlphaGradient = false;
		effect.Data.ColorGradient = false;
		effect.Data.OutlineBorder = false;
		effect.Data.FillObjectBackground = false;
		Utilities.TestEffect (effect, "outlineobject4.png", source_image_name: "outlineobjectinput.png");
	}
	[Test]
	public void OutlineObject5 ()
	{
		OutlineObjectEffect effect = new (Utilities.CreateMockServices ());
		effect.Data.Radius = 0;
		effect.Data.Tolerance = 20;
		effect.Data.AlphaGradient = false;
		effect.Data.ColorGradient = false;
		effect.Data.OutlineBorder = false;
		effect.Data.FillObjectBackground = false;
		Utilities.TestEffect (effect, "outlineobject5.png", source_image_name: "outlineobjectinput.png");
	}
}
