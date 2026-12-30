using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cairo;
using NUnit.Framework;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class PdnFormatTest
{
	[OneTimeSetUp]
	public void Init ()
	{
		Cairo.Module.Initialize ();
		Gdk.Module.Initialize ();
	}

	private static string GetPath (string name)
		=> Utilities.GetAssetPath (System.IO.Path.Combine ("PaintDotNet", name));

	private static PdnImage Read (string name)
	{
		using FileStream stream = File.OpenRead (GetPath (name));
		return PdnReader.Read (stream);
	}

	private static ImageSurface CreateSurface (PdnImage image, PdnLayer layer)
	{
		ImageSurface result = CairoExtensions.CreateImageSurface (Format.Argb32, image.Size.Width, image.Size.Height);
		Span<ColorBgra> pixels = result.GetPixelData ();

		for (int i = 0; i < pixels.Length; i++)
			pixels[i] = layer.Pixels[i].ToPremultipliedAlpha ();

		result.MarkDirty ();
		return result;
	}

	private static ImageSurface Flatten (PdnImage image, params int[] layers)
	{
		ImageSurface result = CairoExtensions.CreateImageSurface (Format.Argb32, image.Size.Width, image.Size.Height);
		using Context g = new (result);

		foreach (PdnLayer layer in layers.Select (index => image.Layers[index])) {
			using ImageSurface surface = CreateSurface (image, layer);
			g.BlendSurface (surface, layer.BlendMode, layer.Opacity / 255.0);
		}

		return result;
	}

	private static void AssertSimilar (ImageSurface actual, string expectedFile, int tolerance)
	{
		using ImageSurface expected = Utilities.LoadImage (GetPath (expectedFile));
		int[] differences = new int[256];

		ReadOnlySpan<ColorBgra> actualPixels = actual.GetReadOnlyPixelData ();
		ReadOnlySpan<ColorBgra> expectedPixels = expected.GetReadOnlyPixelData ();
		Assert.That (actualPixels.Length, Is.EqualTo (expectedPixels.Length));

		for (int i = 0; i < actualPixels.Length; i++) {
			ColorBgra first = actualPixels[i];
			ColorBgra second = expectedPixels[i];
			int difference = Math.Max (
				Math.Max (Math.Abs (first.B - second.B), Math.Abs (first.G - second.G)),
				Math.Max (Math.Abs (first.R - second.R), Math.Abs (first.A - second.A)));
			differences[difference]++;
		}

		Assert.That (
			Array.FindLastIndex (differences, count => count > 0),
			Is.LessThanOrEqualTo (tolerance),
			$"{differences.Skip (tolerance + 1).Sum ()} of {actualPixels.Length} pixels are different.");
	}

	[Test]
	public void Read_Properties ()
	{
		PdnImage image = Read ("two-layers.pdn");

		Assert.That (image.Size, Is.EqualTo (new Size (800, 600)));
		Assert.That (
			image.Layers.Select (layer => (layer.Name, layer.IsVisible, layer.IsBackground, layer.Opacity, layer.BlendMode)),
			Is.EqualTo (new[] {
				("Background", true, true, (byte) 255, BlendMode.Normal),
				("Layer 2", true, false, (byte) 161, BlendMode.Additive),
			}));
		Assert.That (image.Metadata.Select (item => item.Key), Is.EqualTo (new[] { "$exif.tag3", "$exif.tag4", "$exif.tag5", "$exif.tag6" }));
	}

	[Test]
	public void Read_Pixels ()
	{
		PdnImage image = Read ("two-layers.pdn");

		using ImageSurface background = Flatten (image, 0);
		AssertSimilar (background, "two-layers-background.png", 0);

		using ImageSurface translucent = CreateSurface (image, image.Layers[1]);
		using ImageSurface result = CairoExtensions.CreateImageSurface (Format.Argb32, 800, 600);
		using Context g = new (result);
		g.BlendSurface (translucent, BlendMode.Normal, image.Layers[1].Opacity / 255.0);
		AssertSimilar (result, "two-layers-translucent.png", 1);
	}

	[Test]
	public void Read_OldVersion ()
	{
		PdnImage image = Read ("version-3.5.pdn");

		Assert.That (image.Layers.Select (layer => layer.Name), Is.EqualTo (new[] { "Background", "Layer 2" }));
		using ImageSurface result = Flatten (image, 0, 1);
		AssertSimilar (result, "version-3.5.png", 2);
	}

	private static readonly IReadOnlyList<BlendMode> pdn_blend_modes = [
		BlendMode.Normal,
		BlendMode.Multiply,
		BlendMode.Additive,
		BlendMode.ColorBurn,
		BlendMode.ColorDodge,
		BlendMode.Reflect,
		BlendMode.Glow,
		BlendMode.Overlay,
		BlendMode.Difference,
		BlendMode.Negation,
		BlendMode.Lighten,
		BlendMode.Darken,
		BlendMode.Screen,
		BlendMode.Xor,
	];

	[Test]
	public void Read_BlendModes ()
	{
		Assert.That (Read ("blend-modes.pdn").Layers.Select (layer => layer.BlendMode), Is.EqualTo (pdn_blend_modes));
	}

	/// <summary>
	/// The blend modes have the same result as in paint.net.
	/// </summary>
	[Test]
	public void BlendModes_MatchPaintDotNet ([Range (1, 13)] int layer)
	{
		PdnImage image = Read ("blend-modes.pdn");
		using ImageSurface result = Flatten (image, 0, layer);
		AssertSimilar (result, $"blend-{image.Layers[layer].BlendMode}.png", 2);
	}

	/// <summary>
	/// The content without the thumbnail and the compressed pixels
	/// </summary>
	private static byte[] GetObjects (byte[] file)
	{
		int start = 7 + (file[4] | file[5] << 8 | file[6] << 16);
		using MemoryStream stream = new (file[(start + 2)..]);
		System.Formats.Nrbf.NrbfDecoder.Decode (stream, leaveOpen: true);
		return file[start..(start + 2 + (int) stream.Position)];
	}

	private static byte[] Write (PdnImage image)
	{
		using MemoryStream stream = new ();
		PdnWriter.Write (stream, image, [1, 2, 3]);
		return stream.ToArray ();
	}

	/// <summary>
	/// The properties of the document and of the layers have exactly the same content as in a file that was saved with paint.net.
	/// </summary>
	[TestCase ("two-layers.pdn")]
	[TestCase ("blend-modes.pdn")]
	public void Write_SameObjectsAsPaintDotNet (string name)
	{
		byte[] original = File.ReadAllBytes (GetPath (name));
		byte[] result = Write (Read (name));

		Assert.That (GetObjects (result), Is.EqualTo (GetObjects (original)));
	}

	[Test]
	public void Write_CanBeReadAgain ([Values (1, 3, 300)] int layerCount)
	{
		Random random = new (1);
		Size size = layerCount == 1 ? new (700, 500) : new (3, 2);

		PdnImage original = new (
			size,
			[.. Enumerable.Range (0, layerCount).Select (i => new PdnLayer (
				$"Layer {i} \u00E4\u4E2D",
				i % 2 == 0,
				i == 0,
				(byte) (255 - i % 200),
				pdn_blend_modes[i % pdn_blend_modes.Count],
				[.. Enumerable.Range (0, size.Width * size.Height).Select (_ => ColorBgra.FromUInt32 ((uint) random.NextInt64 (uint.MaxValue)))]))],
			[new ("key", "value")]);

		using MemoryStream stream = new (Write (original));
		PdnImage result = PdnReader.Read (stream);

		Assert.That (result.Size, Is.EqualTo (original.Size));
		Assert.That (result.Metadata, Is.EqualTo (original.Metadata));
		Assert.That (
			result.Layers.Select (layer => layer with { Pixels = [] }).Select (layer => layer.ToString ()),
			Is.EqualTo (original.Layers.Select (layer => layer with { Pixels = [] }).Select (layer => layer.ToString ())));

		for (int i = 0; i < layerCount; i++)
			Assert.That (result.Layers[i].Pixels.AsSpan ().SequenceEqual (original.Layers[i].Pixels));

		Assert.That (stream.Position, Is.EqualTo (stream.Length));
	}

	[Test]
	public void Write_Header ()
	{
		byte[] file = Write (Read ("two-layers.pdn"));
		string header = System.Text.Encoding.UTF8.GetString (file, 7, BinaryPrimitives.ReadInt32LittleEndian (file.AsSpan (4)) & 0xFFFFFF);

		Assert.That (header, Is.EqualTo (
			"""<pdnImage width="800" height="600" layers="2" savedWithVersion="4.21.6589.7045"><custom><thumb png="AQID" /></custom></pdnImage>"""));
	}

	/// <summary>
	/// Damaged files result in a message, not in a crash or in very long waiting times.
	/// </summary>
	[Test]
	public void Read_DamagedFiles ()
	{
		byte[] file = File.ReadAllBytes (GetPath ("two-layers.pdn"));
		Random random = new (1);

		for (int length = 0; length < file.Length; length += 97)
			Assert.That (() => PdnReader.Read (new MemoryStream (file[..length])), Throws.InstanceOf<InvalidDataException> ());

		for (int i = 0; i < 1000; i++) {

			byte[] damaged = [.. file];
			damaged[random.Next (1049, 4400)] = (byte) random.Next (256);

			try {
				PdnReader.Read (new MemoryStream (damaged));
			} catch (InvalidDataException) {
				// Some changes don't have an effect on the structure of the file, for example different letters in a name.
			}
		}
	}

	[Test]
	public void Read_OtherFiles ()
	{
		using FileStream stream = File.OpenRead (GetPath ("two-layers-background.png"));
		Assert.That (() => PdnReader.Read (stream), Throws.InstanceOf<InvalidDataException> ());
	}
}
