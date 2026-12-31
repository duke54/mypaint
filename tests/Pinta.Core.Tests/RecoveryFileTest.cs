using System;
using System.IO;
using System.Linq;
using Cairo;
using NUnit.Framework;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class RecoveryFileTest
{
	private string path = string.Empty;

	[OneTimeSetUp]
	public void Init ()
	{
		Module.Initialize ();
	}

	[SetUp]
	public void SetUp ()
	{
		path = System.IO.Path.GetTempFileName ();
	}

	[TearDown]
	public void TearDown ()
	{
		File.Delete (path);
	}

	private static readonly RecoveryInfo info = new () {
		Name = "Bild ü.png",
		FileUri = "file:///tmp/Bild%20%C3%BC.png",
		FileType = "png",
		Width = 30,
		Height = 20,
		Resolution = 300,
		ResolutionUnit = LengthUnit.Inch,
		CurrentLayer = 1,
		Time = new DateTime (2026, 12, 31, 1, 2, 3, DateTimeKind.Utc),
		Layers = [
			new ("Background", 1, false, BlendMode.Normal),
			new ("Layer 2", 0.25, true, BlendMode.Multiply, new LayerContent ("text", "{ \"a\": 1 }", 3, -4, "0123")),
		],
	};

	private static byte[] CreatePixels (int layer)
		=> [.. Enumerable.Range (0, RecoveryFile.GetLength (info)).Select (i => (byte) (i * (layer + 3)))];

	private void WriteFile ()
	{
		using RecoveryFile.Writer writer = new (path, info);
		for (int i = 0; i < info.Layers.Length; i++)
			writer.AddLayer (CreatePixels (i));
		writer.Complete ();
	}

	[Test]
	public void WriteAndRead ()
	{
		WriteFile ();

		RecoveryInfo result = RecoveryFile.ReadInfo (path);
		Assert.That (result with { Layers = info.Layers }, Is.EqualTo (info));
		Assert.That (result.Layers, Is.EqualTo (info.Layers));

		var (_, layers) = RecoveryFile.Read (path);
		Assert.That (layers, Has.Length.EqualTo (2));

		for (int i = 0; i < layers.Length; i++) {
			using ImageSurface layer = layers[i];
			Assert.That (layer.GetSize (), Is.EqualTo (new Size (30, 20)));
			Assert.That (layer.GetData ().ToArray (), Is.EqualTo (CreatePixels (i)));
		}
	}

	[Test]
	public void IncompleteFilesAreRejected ()
	{
		WriteFile ();
		byte[] data = File.ReadAllBytes (path);

		File.WriteAllBytes (path, data[..(data.Length / 2)]);
		Assert.That (() => RecoveryFile.Read (path), Throws.InstanceOf<IOException> ());

		File.WriteAllBytes (path, data[..10]);
		Assert.That (() => RecoveryFile.ReadInfo (path), Throws.InstanceOf<IOException> ());

		File.WriteAllBytes (path, [.. "something else"u8]);
		Assert.That (() => RecoveryFile.ReadInfo (path), Throws.InstanceOf<InvalidDataException> ());
	}
}
