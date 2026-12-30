using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cairo;
using GdkPixbuf;
using NUnit.Framework;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class ImageFileResolutionTest
{
	[OneTimeSetUp]
	public void Init ()
	{
		Cairo.Module.Initialize ();
		Gdk.Module.Initialize ();
	}

	private static ImageResolution? Read (byte[] file)
	{
		using MemoryStream stream = new (file);
		return ImageFileResolution.Read (stream);
	}

	private static byte[] LoadAsset (string name)
		=> File.ReadAllBytes (System.IO.Path.Combine (Utilities.GetAssetPath ("Resolution"), name));

	/// <summary>
	/// These files were created by another program.
	/// </summary>
	[TestCase ("jfif-300-per-inch.jpg", 300, LengthUnit.Inch)]
	[TestCase ("exif-118.11-per-centimeter.jpg", 118.11, LengthUnit.Centimeter)]
	[TestCase ("exif-118.11-per-centimeter.webp", 118.11, LengthUnit.Centimeter)]
	[TestCase ("150-per-inch.tif", 150, LengthUnit.Inch)]
	[TestCase ("big-endian-600-per-inch.tif", 600, LengthUnit.Inch)]
	[TestCase ("72-per-inch.png", 72, LengthUnit.Inch)]
	[TestCase ("120-per-inch.bmp", 120, LengthUnit.Inch)]
	public void ReadsFilesOfOtherPrograms (string name, double value, LengthUnit unit)
		=> Assert.That (Read (LoadAsset (name)), Is.EqualTo (new ImageResolution (value, unit)));

	[Test]
	public void FileWithoutResolution ()
	{
		Assert.That (Read (LoadAsset ("unknown.png")), Is.Null);
		Assert.That (Read ([]), Is.Null);
		Assert.That (Read ([1, 2, 3, 4]), Is.Null);
	}

	private static byte[] CreateFile (string format)
	{
		using ImageSurface image = CairoExtensions.CreateImageSurface (Format.Argb32, 21, 13);
		Span<ColorBgra> pixels = image.GetPixelData ();
		for (int i = 0; i < pixels.Length; i++)
			pixels[i] = ColorBgra.FromBgr ((byte) i, (byte) (i / 2), 100);
		image.MarkDirty ();

		if (format == "tiff") {
			using Pixbuf pixbuf = image.ToPixbuf (includeAlpha: false);
			return pixbuf.SaveToBuffer (format);
		}

		ConfigurableExporter exporter = format switch {
			"bmp" => new BmpExporter (),
			"jpeg" => new JpegExporter (),
			"png" => new PngExporter (),
			_ => throw new ArgumentException (format),
		};
		return exporter.Encode (image, exporter.CreateDefaultOptions ()).Data;
	}

	private static ColorBgra[] LoadPixels (byte[] file)
	{
		using GLib.Bytes bytes = GLib.Bytes.New (file);
		using Gio.MemoryInputStream stream = Gio.MemoryInputStream.NewFromBytes (bytes);
		using Pixbuf pixbuf = Pixbuf.NewFromStream (stream, null)!;
		using ImageSurface surface = CairoExtensions.CreateImageSurface (Format.Argb32, pixbuf.Width, pixbuf.Height);
		using Context g = new (surface);
		g.DrawPixbuf (pixbuf, PointD.Zero);
		return surface.GetReadOnlyPixelData ().ToArray ();
	}

	/// <summary>
	/// The resolution is replaced, and the image stays the same.
	/// </summary>
	[Test]
	public void WrittenResolutionCanBeRead (
		[Values ("bmp", "jpeg", "png", "tiff")] string format,
		[Values (72, 96, 300, 1200)] double pixelsPerInch)
	{
		byte[] original = CreateFile (format);
		byte[] intermediate = ImageFileResolution.Write (original, new ImageResolution (55, LengthUnit.Inch));
		byte[] result = ImageFileResolution.Write (intermediate, new ImageResolution (pixelsPerInch, LengthUnit.Inch));

		Assert.That (Read (intermediate), Is.EqualTo (new ImageResolution (55, LengthUnit.Inch)));
		Assert.That (Read (result), Is.EqualTo (new ImageResolution (pixelsPerInch, LengthUnit.Inch)));
		Assert.That (LoadPixels (result), Is.EqualTo (LoadPixels (original)));
	}

	[TestCase ("bmp", 1)]
	[TestCase ("jpeg", 0.001)]
	[TestCase ("png", 0.01)]
	[TestCase ("tiff", 0.0001)]
	public void CentimetersCanBeWritten (string format, double tolerance)
	{
		byte[] result = ImageFileResolution.Write (CreateFile (format), new ImageResolution (100, LengthUnit.Centimeter));
		Assert.That (Read (result)!.Value.GetPixelsPer (LengthUnit.Inch), Is.EqualTo (254).Within (tolerance));
	}

	[TestCase ("exif-118.11-per-centimeter.webp")]
	public void WebP (string name)
	{
		byte[] original = LoadAsset (name);
		byte[] result = ImageFileResolution.Write (original, new ImageResolution (72.5, LengthUnit.Inch));
		Assert.That (Read (result), Is.EqualTo (new ImageResolution (72.5, LengthUnit.Inch)));
		Assert.That (BitConverter.ToInt32 (result, 4), Is.EqualTo (result.Length - 8));
	}

	/// <summary>
	/// Wrong files must neither cause an exception nor an endless loop.
	/// </summary>
	[Test]
	public void DamagedFiles ()
	{
		Random random = new (1);

		foreach (string path in Directory.GetFiles (Utilities.GetAssetPath ("Resolution"))) {

			byte[] file = File.ReadAllBytes (path);

			for (int length = 0; length < Math.Min (file.Length, 200); length++)
				Assert.DoesNotThrow (() => Read (file[..length]));

			for (int i = 0; i < 2000; i++) {
				byte[] damaged = [.. file];
				for (int j = 0; j < 3; j++)
					damaged[random.Next (Math.Min (file.Length, 200))] = (byte) random.Next (256);
				Assert.DoesNotThrow (() => Read (damaged));
			}
		}
	}

	[Test]
	public void PaintDotNetMetadata ()
	{
		KeyValuePair<string, string>[] metadata = [
			new ("$exif.tag0", "<exif id=\"305\" len=\"2\" type=\"2\" value=\"QQA=\" />"),
			new ("$exif.tag1", "<exif id=\"296\" len=\"2\" type=\"3\" value=\"AgA=\" />"),
			new ("$exif.tag2", "<exif id=\"282\" len=\"8\" type=\"5\" value=\"YAAAAAEAAAA=\" />"),
			new ("$exif.tag3", "<exif id=\"283\" len=\"8\" type=\"5\" value=\"YAAAAAEAAAA=\" />"),
			new ("other", "text"),
		];

		Assert.That (PdnResolution.Read (metadata), Is.EqualTo (new ImageResolution (96, LengthUnit.Inch)));
		Assert.That (PdnResolution.Read (metadata.Take (2)), Is.Null);

		// The original program would create the same entries.
		Assert.That (PdnResolution.Write ([.. metadata], new ImageResolution (96, LengthUnit.Inch)), Is.EquivalentTo (metadata));

		ImageResolution resolution = new (118.11, LengthUnit.Centimeter);
		var changed = PdnResolution.Write ([.. metadata], resolution);
		Assert.That (changed, Has.Length.EqualTo (metadata.Length));
		Assert.That (changed, Does.Contain (metadata[0]).And.Contain (metadata[4]));
		Assert.That (PdnResolution.Read (changed), Is.EqualTo (resolution));
	}

	[Test]
	public void UnitsCanBeConverted ()
	{
		ImageResolution resolution = new (254, LengthUnit.Inch);
		Assert.That (resolution.GetPixelsPer (LengthUnit.Centimeter), Is.EqualTo (100).Within (1e-9));
		Assert.That (resolution.PixelsPerMeter, Is.EqualTo (10000).Within (1e-6));
		Assert.That (resolution.ConvertTo (LengthUnit.Centimeter).ConvertTo (LengthUnit.Inch).Value, Is.EqualTo (254).Within (1e-9));
	}
}
