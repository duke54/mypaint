using System.IO;
using System.Linq;
using Cairo;
using NUnit.Framework;

namespace Pinta.Core.Tests;

/// <summary>
/// The files contain one color, with a color profile that is similar to Adobe RGB.
/// </summary>
[TestFixture]
internal sealed class TiffColorProfileTest
{
	private static string GetPath (string extension)
		=> System.IO.Path.Combine (Utilities.GetAssetPath ("ColorProfiles"), "200-100-50-wide-gamut." + extension);

	/// <summary>
	/// Determined with the image library Pillow
	/// </summary>
	private static readonly ColorBgra expected_color = ColorBgra.FromBgr (42, 100, 227);

	[OneTimeSetUp]
	public void Init ()
	{
		Cairo.Module.Initialize ();
		Gdk.Module.Initialize ();
	}

	/// <summary>
	/// If this fails with a new version of the library GdkPixbuf, other formats need the conversion too.
	/// </summary>
	[Test]
	public void OtherFormatsAreConvertedByTheLibrary ()
		=> Assert.That (PixelConversion.DecodePixels (File.ReadAllBytes (GetPath ("png"))), Is.All.EqualTo (expected_color));

	[Test]
	public void TiffIsConverted ()
	{
		using FileStream stream = File.OpenRead (GetPath ("tif"));
		byte[]? profile = TiffColorProfile.Read (stream);
		Assert.That (profile, Is.Not.Null);

		using ImageSurface image = CairoExtensions.CreateImageSurface (Format.Argb32, 3, 1);
		ColorBgra color = ColorBgra.FromBgr (50, 100, 200);
		image.GetPixelData ()[0] = color;
		image.GetPixelData ()[1] = ColorBgra.FromBgra (50, 100, 200, 100).ToPremultipliedAlpha ();
		image.MarkDirty ();

		TiffColorProfile.ConvertToSrgb (image, profile!);
		ColorBgra[] result = image.GetReadOnlyPixelData ().ToArray ();
		Assert.That (result[0], Is.EqualTo (expected_color));
		Assert.That (result[1].A, Is.EqualTo (100));
		Assert.That (result[1].R, Is.EqualTo (227 * 100 / 255).Within (1));
		Assert.That (result[2], Is.EqualTo (ColorBgra.Transparent));
	}

	[Test]
	public void OtherFilesAreIgnored ()
	{
		using FileStream stream = File.OpenRead (GetPath ("png"));
		Assert.That (TiffColorProfile.Read (stream), Is.Null);
		Assert.That (TiffColorProfile.Read (new MemoryStream ([1])), Is.Null);
	}

	[Test]
	public void DamagedProfile ()
	{
		using ImageSurface image = CairoExtensions.CreateImageSurface (Format.Argb32, 1, 1);
		Assert.DoesNotThrow (() => TiffColorProfile.ConvertToSrgb (image, [.. Enumerable.Range (0, 200).Select (i => (byte) i)]));
	}
}
