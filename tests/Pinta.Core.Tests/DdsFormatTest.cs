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
			format.EncodeRow (Enumerable.Repeat (color, 16).ToArray (), new Size (4, 4), 0, new DdsEncodingOptions (4), data);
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
			format.EncodeRow (colors, new Size (4, 4), 0, default, data);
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

		format.EncodeRow (colors, new Size (4, 4), 0, default, data);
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

	/// <summary>
	/// Different methods result in different files, and only the smaller images are affected.
	/// </summary>
	[Test]
	public void MipMaps_Resampling ()
	{
		DdsFormat exporter = new ();
		SaveOptions options = exporter.CreateDefaultOptions ().With (DdsFormat.MIP_MAPS, 1);
		using ImageSurface image = CreateImage (32, 32, false);
		int firstImage = 128 + 32 * 32 / 2;

		byte[] fant = exporter.Encode (image, options).Data;
		byte[] nearest = exporter.Encode (image, options.With (DdsFormat.RESAMPLING, ResamplingModeExtensions.ResizeModes.IndexOf (ResamplingMode.NearestNeighbor))).Data;
		byte[] withoutGamma = exporter.Encode (image, options.With (DdsFormat.GAMMA_CORRECTION, 0)).Data;

		Assert.That (nearest[..firstImage], Is.EqualTo (fant[..firstImage]));
		Assert.That (withoutGamma[..firstImage], Is.EqualTo (fant[..firstImage]));
		Assert.That (nearest, Is.Not.EqualTo (fant));
		Assert.That (withoutGamma, Is.Not.EqualTo (fant));
	}

	/// <summary>
	/// The color of a point on the surface of a cube only depends on its position in space. This is why colors are
	/// similar at both sides of each edge, if the sides are arranged correctly.
	/// </summary>
	/// <param name="u">From left to right, -1 to 1</param>
	/// <param name="v">From top to bottom, -1 to 1</param>
	private static ColorBgra GetCubeColor (int face, double u, double v)
	{
		// The definition of the sides in Direct3D
		var (x, y, z) = face switch {
			0 => (1.0, -v, -u),
			1 => (-1.0, -v, u),
			2 => (u, 1.0, v),
			3 => (u, -1.0, -v),
			4 => (u, -v, 1.0),
			_ => (-u, -v, -1.0),
		};
		return ColorBgra.FromBgr ((byte) (127.5 + 120 * x), (byte) (127.5 + 120 * y), (byte) (127.5 + 120 * z));
	}

	private static ColorBgra[] CreateFace (int face, int length)
		=> [..
			from y in Enumerable.Range (0, length)
			from x in Enumerable.Range (0, length)
			select GetCubeColor (face, (2 * x + 1.0) / length - 1, (2 * y + 1.0) / length - 1)];

	[Test]
	public void CubeMap_SidesFitTogether ([Values] bool isVertical)
	{
		const int length = 16;
		Size size = isVertical ? new (3 * length, 4 * length) : new (4 * length, 3 * length);
		ColorBgra[] image = new ColorBgra[size.Width * size.Height];

		Assert.That (CubeMap.GetFaceLength (size), Is.EqualTo (length));

		for (int face = 0; face < CubeMap.FACE_COUNT; face++) {
			ColorBgra[] expected = CreateFace (face, length);
			CubeMap.SetFace (image, size, face, expected);

			ColorBgra[] actual = new ColorBgra[length * length];
			CubeMap.GetFace (image, size, face, actual);
			Assert.That (actual, Is.EqualTo (expected));
		}

		Assert.That (image.Count (color => color.A != 0), Is.EqualTo (6 * length * length));

		int comparisons = 0;

		for (int y = 0; y < size.Height; y++) {
			for (int x = 0; x < size.Width; x++) {
				if (x > 0)
					Compare (image[y * size.Width + x - 1], image[y * size.Width + x]);
				if (y > 0)
					Compare (image[(y - 1) * size.Width + x], image[y * size.Width + x]);
			}
		}

		Assert.That (comparisons, Is.GreaterThan (6 * 2 * length * (length - 1))); // Including the edges

		void Compare (ColorBgra first, ColorBgra second)
		{
			if (first.A == 0 || second.A == 0)
				return;

			comparisons++;
			for (int channel = 0; channel < 3; channel++)
				Assert.That (Math.Abs (first[channel] - second[channel]), Is.LessThanOrEqualTo (2 * 240 / length));
		}
	}

	[Test]
	public void CubeMap_CanBeReadAgain (
		[Values ("BC1 (Linear, DXT1)", "BC7 (sRGB, DX 11+)", "B8G8R8A8 (Linear, A8R8G8B8)")] string label,
		[Values] bool hasMipMaps,
		[Values] bool isVertical)
	{
		const int length = 32;
		Size size = isVertical ? new (3 * length, 4 * length) : new (4 * length, 3 * length);
		using ImageSurface image = CairoExtensions.CreateImageSurface (Format.Argb32, size.Width, size.Height);
		for (int face = 0; face < CubeMap.FACE_COUNT; face++)
			CubeMap.SetFace (image.GetPixelData (), size, face, CreateFace (face, length));
		image.MarkDirty ();

		DdsFormat exporter = new ();
		SaveOptions options = exporter.CreateDefaultOptions ()
			.With (DdsFormat.FORMAT, DdsPixelFormat.All.Select (f => f.Label).ToList ().IndexOf (label))
			.With (DdsFormat.CUBE_MAP, 1)
			.With (DdsFormat.MIP_MAPS, hasMipMaps ? 1 : 0);

		EncodedImage result = exporter.Encode (image, options);
		Assert.That (GetMeanSquaredError (result.Preview, image.GetReadOnlyPixelData (), 4), Is.LessThan (30));

		DdsReader.Image loaded = Read (result.Data);
		Assert.That (loaded.Size, Is.EqualTo (new Size (4 * length, 3 * length)));

		for (int face = 0; face < CubeMap.FACE_COUNT; face++) {
			ColorBgra[] expected = new ColorBgra[length * length];
			ColorBgra[] actual = new ColorBgra[length * length];
			CubeMap.GetFace (result.Preview, size, face, expected);
			CubeMap.GetFace (loaded.Pixels, loaded.Size, face, actual);
			Assert.That (actual, Is.EqualTo (expected));
		}

		Assert.That (() => Read (result.Data[..^1]), hasMipMaps ? Throws.Nothing : Throws.InstanceOf<InvalidDataException> ());
	}

	[Test]
	public void CubeMap_NeedsSuitableImage ()
	{
		DdsFormat exporter = new ();
		using ImageSurface image = CreateImage (40, 31, false);
		Assert.That (
			() => exporter.Encode (image, exporter.CreateDefaultOptions ().With (DdsFormat.CUBE_MAP, 1)),
			Throws.InstanceOf<UnsuitableImageException> ());
	}

	/// <summary>
	/// The average of an area is closer to the original with dithering, although single pixels differ more.
	/// </summary>
	[Test]
	public void Dithering ([Values ("BC1 (Linear, DXT1)", "BC3 (Linear, DXT5)", "B5G6R5 (Linear, R5G6B5)", "B4G4R4A4 (Linear, A4R4G4B4)")] string label)
	{
		const int size = 128;
		using ImageSurface image = CairoExtensions.CreateImageSurface (Format.Argb32, size, size);
		Span<ColorBgra> pixels = image.GetPixelData ();
		for (int y = 0; y < size; y++)
			for (int x = 0; x < size; x++)
				pixels[y * size + x] = ColorBgra.FromBgr ((byte) (100 + x / 4), (byte) (80 + (x + y) / 8), (byte) (60 + y / 4));
		image.MarkDirty ();

		DdsFormat exporter = new ();
		SaveOptions options = exporter.CreateDefaultOptions ().With (DdsFormat.FORMAT, DdsPixelFormat.All.Select (f => f.Label).ToList ().IndexOf (label));

		double without = GetErrorOfAreas (exporter.Encode (image, options).Preview);
		double with = GetErrorOfAreas (exporter.Encode (image, options.With (DdsFormat.DITHERING, 1)).Preview);
		TestContext.Out.WriteLine ($"{label}: {without:0.000} without dithering, {with:0.000} with dithering");
		Assert.That (with, Is.LessThan (without * 0.6));

		double GetErrorOfAreas (ColorBgra[] actual)
		{
			const int area = 8;
			ReadOnlySpan<ColorBgra> expected = image.GetReadOnlyPixelData ();
			double result = 0;

			for (int top = 0; top < size; top += area) {
				for (int left = 0; left < size; left += area) {
					for (int channel = 0; channel < 3; channel++) {
						int sum = 0;
						for (int i = 0; i < area * area; i++) {
							int position = (top + i / area) * size + left + i % area;
							sum += actual[position][channel] - expected[position][channel];
						}
						result += Math.Pow (sum / (double) (area * area), 2);
					}
				}
			}

			return result / (size / area * (size / area) * 3);
		}
	}

	[Test]
	public void PerceptualErrorMetric ()
	{
		DdsFormat exporter = new ();
		using ImageSurface image = CreateImage (128, 80, false);
		SaveOptions options = exporter.CreateDefaultOptions ();

		ColorBgra[] uniform = exporter.Encode (image, options).Preview;
		ColorBgra[] perceptual = exporter.Encode (image, options.With (DdsFormat.ERROR_METRIC, 1)).Preview;

		Assert.That (GetVisibleError (perceptual), Is.LessThan (GetVisibleError (uniform)));
		Assert.That (GetMeanSquaredError (perceptual, image.GetReadOnlyPixelData (), 3), Is.GreaterThan (GetMeanSquaredError (uniform, image.GetReadOnlyPixelData (), 3)));

		double GetVisibleError (ColorBgra[] actual)
		{
			ReadOnlySpan<ColorBgra> expected = image.GetReadOnlyPixelData ();
			double result = 0;
			for (int i = 0; i < actual.Length; i++)
				result +=
					0.2126 * Math.Pow (actual[i].R - expected[i].R, 2) +
					0.7152 * Math.Pow (actual[i].G - expected[i].G, 2) +
					0.0722 * Math.Pow (actual[i].B - expected[i].B, 2);
			return result;
		}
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
