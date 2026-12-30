using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Cairo;
using NUnit.Framework;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class DdsFormatTest
{
	[OneTimeSetUp]
	public void Init ()
	{
		Cairo.Module.Initialize ();
		Gdk.Module.Initialize ();
	}

	private static byte[] LoadAsset (string name)
		=> File.ReadAllBytes (System.IO.Path.Combine (Utilities.GetAssetPath ("Dds"), name));

	private static DdsReader.Image Read (byte[] file)
	{
		using MemoryStream stream = new (file);
		return DdsReader.Read (stream);
	}

	private static ColorBgra[] Premultiply (IEnumerable<ColorBgra> pixels)
		=> [.. pixels.Select (pixel => pixel.ToPremultipliedAlpha ())];

	private static double GetMeanSquaredError (ReadOnlySpan<ColorBgra> first, ReadOnlySpan<ColorBgra> second, int channels)
	{
		Assert.That (first.Length, Is.EqualTo (second.Length));

		double sum = 0;
		for (int i = 0; i < first.Length; i++)
			for (int channel = 0; channel < channels; channel++)
				sum += Math.Pow (first[i][channel] - second[i][channel], 2);

		return sum / first.Length / channels;
	}

	/// <summary>
	/// The compressed files contain random numbers, so all variants of the blocks occur.
	/// The expected images were created with the library Pillow. Its results can be rounded in another way.
	/// </summary>
	[TestCase ("bc1", 1)]
	[TestCase ("bc2", 2)]
	[TestCase ("bc3", 2)]
	[TestCase ("bc4", 1)]
	[TestCase ("bc5", 1)]
	[TestCase ("bc5-signed", 1)]
	[TestCase ("bc7", 0)]
	[TestCase ("uncompressed", 0)]
	[TestCase ("uncompressed-24", 0)]
	[TestCase ("gray", 0)]
	public void ReadsFilesOfOtherPrograms (string name, int tolerance)
	{
		ColorBgra[] actual = Premultiply (Read (LoadAsset (name + ".dds")).Pixels);
		ColorBgra[] expected = PixelConversion.DecodePixels (LoadAsset (name + ".png"));

		Assert.That (actual, Has.Length.EqualTo (expected.Length));

		for (int i = 0; i < actual.Length; i++)
			for (int channel = 0; channel < 4; channel++)
				Assert.That ((int) actual[i][channel], Is.EqualTo ((int) expected[i][channel]).Within (tolerance), $"Pixel {i}, channel {channel}");
	}

	private static ImageSurface CreateImage (int width, int height, bool isTranslucent)
	{
		ImageSurface result = CairoExtensions.CreateImageSurface (Format.Argb32, width, height);
		Span<ColorBgra> pixels = result.GetPixelData ();

		for (int y = 0; y < height; y++)
			for (int x = 0; x < width; x++) {
				byte alpha = isTranslucent ? (byte) (100 + 155 * x / width) : (byte) 255;
				bool isEdge = (x - 60) * (x - 60) + (y - 40) * (y - 40) < 700;
				pixels[y * width + x] = (isEdge
					? ColorBgra.FromBgra (20, 200, 250, alpha)
					: ColorBgra.FromBgra ((byte) (x * 255 / width), (byte) (y * 255 / height), (byte) (128 + 100 * Math.Sin (x / 9.0)), alpha)).ToPremultipliedAlpha ();
			}

		result.MarkDirty ();
		return result;
	}

	private static IEnumerable<int> Formats
		=> Enumerable.Range (0, DdsPixelFormat.All.Length);

	/// <summary>
	/// The preview shows what is contained in the file.
	/// </summary>
	[Test]
	public void AllFormatsCanBeReadAgain ([ValueSource (nameof (Formats))] int format, [Values] bool isTranslucent, [Values] bool hasMipMaps)
	{
		DdsFormat exporter = new ();
		SaveOptions options = exporter.CreateDefaultOptions ().With (DdsFormat.FORMAT, format).With (DdsFormat.MIP_MAPS, hasMipMaps ? 1 : 0);
		using ImageSurface image = CreateImage (121, 78, isTranslucent);

		EncodedImage result = exporter.Encode (image, options);
		DdsReader.Image loaded = Read (result.Data);

		Assert.That (loaded.Size, Is.EqualTo (new Size (121, 78)));
		Assert.That (Premultiply (loaded.Pixels), Is.EqualTo (result.Preview));
	}

	// The errors are measured with the squared differences of values from 0 to 255.
	[TestCase ("BC1 (Linear, DXT1)", 3, 12)]
	[TestCase ("BC2 (Linear, DXT3)", 3, 12)]
	[TestCase ("BC3 (Linear, DXT5)", 3, 12)]
	[TestCase ("BC3 (Linear, RXGB)", 3, 12)]
	[TestCase ("BC7 (Linear, DX 11+)", 3, 1.6)]
	[TestCase ("B8G8R8A8 (Linear, A8R8G8B8)", 4, 0)]
	[TestCase ("R8G8B8A8 (sRGB, DX 10+)", 4, 0)]
	[TestCase ("B8G8R8 (Linear, R8G8B8)", 3, 0)]
	[TestCase ("B5G6R5 (Linear, R5G6B5)", 3, 6)]
	[TestCase ("B4G4R4A4 (Linear, A4R4G4B4)", 3, 26)]
	public void Quality (string label, int channels, double maximumError)
	{
		DdsFormat exporter = new ();
		int format = DdsPixelFormat.All.Select (f => f.Label).ToList ().IndexOf (label);
		using ImageSurface image = CreateImage (128, 80, false);

		EncodedImage result = exporter.Encode (image, exporter.CreateDefaultOptions ().With (DdsFormat.FORMAT, format));
		Assert.That (GetMeanSquaredError (result.Preview, image.GetReadOnlyPixelData (), channels), Is.LessThanOrEqualTo (maximumError));
	}

	[Test]
	public void SlowerCompressionIsBetter ()
	{
		DdsFormat exporter = new ();
		int format = DdsPixelFormat.All.Select (f => f.Compression).ToList ().IndexOf (DdsCompression.Bc7);
		using ImageSurface image = CreateImage (128, 80, false);

		double[] errors = [.. Enumerable.Range (0, 3).Select (speed => GetMeanSquaredError (
			exporter.Encode (image, exporter.CreateDefaultOptions ().With (DdsFormat.FORMAT, format).With (DdsFormat.SPEED, speed)).Preview,
			image.GetReadOnlyPixelData (),
			3))];

		TestContext.Out.WriteLine (string.Join (", ", errors));
		Assert.That (errors, Is.Ordered.Descending);
		Assert.That (errors[2], Is.LessThan (errors[0]));
	}

	/// <summary>
	/// Blocks with a single color need a special treatment, because the endpoints have less than 8 bits.
	/// </summary>
	[Test]
	public void SingleColors ([Values ("DXT1", "DXT5", null)] string? code)
	{
		DdsPixelFormat format = DdsPixelFormat.All.First (f => code is null ? f.Compression == DdsCompression.Bc7 : f.FourCharacterCode == code);
		Random random = new (1);
		byte[] data = new byte[format.BlockLength];
		ColorBgra[] result = new ColorBgra[16];

		for (int i = 0; i < 500; i++) {
			ColorBgra color = ColorBgra.FromUInt32 ((uint) random.NextInt64 (uint.MaxValue) | 0xFF000000);
			format.EncodeRow (Enumerable.Repeat (color, 16).ToArray (), new Size (4, 4), 0, 4, data);
			format.DecodeRow (data, result, new Size (4, 4), 0);

			foreach (ColorBgra actual in result)
				for (int channel = 0; channel < 4; channel++)
					Assert.That ((int) actual[channel], Is.EqualTo ((int) color[channel]).Within (code is null ? 1 : 2));
		}
	}

	[Test]
	public void Bc1_TransparentPixels ()
	{
		DdsPixelFormat format = DdsPixelFormat.All.First (f => f.FourCharacterCode == "DXT1");
		Random random = new (1);
		byte[] data = new byte[8];
		ColorBgra[] result = new ColorBgra[16];

		for (int count = 0; count <= 16; count++) {
			ColorBgra[] colors = [.. Enumerable.Range (0, 16).Select (i => i < count ? ColorBgra.Transparent : ColorBgra.FromBgr ((byte) (i * 16), 100, (byte) random.Next (256)))];
			format.EncodeRow (colors, new Size (4, 4), 0, 0, data);
			format.DecodeRow (data, result, new Size (4, 4), 0);
			Assert.That (result.Select (color => color.A), Is.EqualTo (colors.Select (color => color.A)));
		}
	}

	[Test]
	public void ChannelsOfNormalMaps ([Values ("BC5U", "BC5S", "BC4U", "RXGB")] string code)
	{
		DdsPixelFormat format = DdsPixelFormat.All.First (f => f.FourCharacterCode == code);
		byte[] data = new byte[format.BlockLength];
		ColorBgra[] result = new ColorBgra[16];
		ColorBgra[] colors = [.. Enumerable.Range (0, 16).Select (i => code == "BC4U"
			? ColorBgra.FromBgr ((byte) (100 + i), (byte) (100 + i), (byte) (100 + i))
			: ColorBgra.FromBgr (code == "BC5S" ? (byte) 128 : (byte) 0, (byte) (240 - 2 * i), (byte) (i * 3)))];

		format.EncodeRow (colors, new Size (4, 4), 0, 0, data);
		format.DecodeRow (data, result, new Size (4, 4), 0);
		Assert.That (GetMeanSquaredError (result, colors, 3), Is.LessThan (4));
	}

	/// <summary>
	/// 5x3 pixels, followed by 2x1 and 1x1 pixels
	/// </summary>
	[Test]
	public void MipMaps ()
	{
		DdsFormat exporter = new ();
		SaveOptions options = exporter.CreateDefaultOptions ().With (DdsFormat.MIP_MAPS, 1);
		using ImageSurface image = CreateImage (5, 3, false);

		byte[] compressed = exporter.Encode (image, options).Data;
		Assert.That (BitConverter.ToInt32 (compressed, 28), Is.EqualTo (3));
		Assert.That (compressed, Has.Length.EqualTo (128 + 8 * (2 + 1 + 1)));

		int format = DdsPixelFormat.All.Select (f => f.Label).ToList ().IndexOf ("B8G8R8 (Linear, R8G8B8)");
		byte[] uncompressed = exporter.Encode (image, options.With (DdsFormat.FORMAT, format)).Data;
		Assert.That (uncompressed, Has.Length.EqualTo (128 + 3 * (15 + 2 + 1)));
	}

	[Test]
	public void DamagedFiles ()
	{
		Random random = new (1);

		foreach (string path in Directory.GetFiles (Utilities.GetAssetPath ("Dds"), "*.dds")) {

			byte[] file = File.ReadAllBytes (path);

			Assert.That (() => Read (file[..^1]), Throws.InstanceOf<InvalidDataException> ());
			Assert.That (() => Read (file[..50]), Throws.InstanceOf<InvalidDataException> ());

			for (int i = 0; i < 300; i++) {
				byte[] damaged = [.. file];
				for (int j = 0; j < 2; j++)
					damaged[random.Next (148)] = (byte) random.Next (256);

				try {
					Read (damaged);
				} catch (InvalidDataException) {
					// This is the only exception that is allowed.
				}
			}
		}
	}
}
