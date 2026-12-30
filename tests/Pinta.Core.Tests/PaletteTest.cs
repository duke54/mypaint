using System.Linq;
using Cairo;
using NUnit.Framework;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class PaletteTest
{
	[Test]
	public void DefaultPalette ()
	{
		Palette palette = PaletteHelper.CreateDefault ();

		Assert.That (palette.Colors, Has.Count.EqualTo (96));
		Assert.That (palette.Colors[0], Is.EqualTo (new Color (0, 0, 0)));
		Assert.That (palette.Colors[2], Is.EqualTo (new Color (1, 0, 0)));
		Assert.That (palette.Colors[16], Is.EqualTo (new Color (1, 1, 1)));

		// The last two rows are translucent versions of the first two rows.
		Assert.That (palette.Colors.Take (64).All (color => color.A == 1));
		Assert.That (palette.Colors.Skip (64), Is.EqualTo (palette.Colors.Take (32).Select (color => color with { A = 128 / 255.0 })));
	}

	[Test]
	public void FormerDefaultPaletteIsRecognized ()
	{
		Palette palette = PaletteHelper.CreateDefault ();
		Assert.That (palette.IsFormerDefault (), Is.False);

		palette.Load (PaletteHelper.EnumerateFormerDefaultColors ());
		Assert.That (palette.IsFormerDefault (), Is.True);

		palette.SetColor (3, new Color (0.5, 0.25, 0));
		Assert.That (palette.IsFormerDefault (), Is.False);
	}
}
