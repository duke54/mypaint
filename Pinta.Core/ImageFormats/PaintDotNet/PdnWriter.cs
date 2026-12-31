using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace Pinta.Core;

/// <summary>
/// Creates files that can be opened with paint.net 4.2 and later versions.
/// </summary>
internal static class PdnWriter
{
	private const int PIXEL_LENGTH = 4;

	/// <summary>
	/// The length of the parts of a layer that are compressed separately.
	/// </summary>
	private const int CHUNK_LENGTH = 256 * 1024;

	/// <summary>
	/// The version of paint.net with the same file structure. Later versions can open its files.
	/// </summary>
	private static readonly Version version = new (4, 21, 6589, 7045);

	private static readonly string data_library = $"PaintDotNet.Data, Version={version}, Culture=neutral, PublicKeyToken=null";
	private static readonly string core_library = $"PaintDotNet.Core, Version={version}, Culture=neutral, PublicKeyToken=null";

	private const string STRING_TYPE = "[System.String, mscorlib, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089]";
	private const string METADATA_TYPE = $"System.Collections.Generic.KeyValuePair`2[{STRING_TYPE},{STRING_TYPE}]";

	/// <param name="thumbnail">The content of a PNG file</param>
	public static void Write (Stream stream, PdnImage image, byte[] thumbnail)
	{
		WriteHeader (stream, image, thumbnail);
		NrbfWriter.Write (stream, CreateDocument (image));

		foreach (PdnLayer layer in image.Layers)
			WritePixels (stream, layer.Pixels);
	}

	private static void WriteHeader (Stream stream, PdnImage image, byte[] thumbnail)
	{
		byte[] header = Encoding.UTF8.GetBytes (
			$"""<pdnImage width="{image.Size.Width}" height="{image.Size.Height}" layers="{image.Layers.Length}" savedWithVersion="{version}">"""
			+ $"""<custom><thumb png="{Convert.ToBase64String (thumbnail)}" /></custom></pdnImage>""");

		Span<byte> length = stackalloc byte[4];
		BinaryPrimitives.WriteInt32LittleEndian (length, header.Length);

		stream.Write ("PDN3"u8);
		stream.Write (length[..3]);
		stream.Write (header);
		stream.Write ([0, 1]); // The objects aren't compressed.
	}

	private static NrbfObject CreateDocument (PdnImage image)
	{
		NrbfArray emptyMetadata = new (METADATA_TYPE, []);
		NrbfObject[] layers = [.. image.Layers.Select (layer => CreateLayer (
			layer,
			image.Size,
			layer.Metadata.IsEmpty ? emptyMetadata : CreateMetadata (layer.Metadata)))];

		NrbfObject document = new (PdnNames.DOCUMENT, data_library);

		// The list has a larger array with unused elements at the end.
		NrbfObject?[] items = new NrbfObject?[Math.Max (4, BitOperations.RoundUpToPowerOf2 ((uint) layers.Length))];
		layers.CopyTo (items, 0);

		NrbfObject layerList = new (PdnNames.LAYER_LIST, data_library) {
			Members = {
				("parent", document),
				("ArrayList+_items", new NrbfArray (null, items)),
				("ArrayList+_size", layers.Length),
				("ArrayList+_version", layers.Length),
			},
		};

		NrbfObject savedWith = new ("System.Version", null) {
			Members = {
				("_Major", version.Major),
				("_Minor", version.Minor),
				("_Build", version.Build),
				("_Revision", version.Revision),
			},
		};

		document.Members.AddRange ([
			("isDisposed", false),
			("layers", layerList),
			("width", image.Size.Width),
			("height", image.Size.Height),
			("savedWith", savedWith),
			("userMetadataItems", CreateMetadata (image.Metadata)),
		]);

		return document;
	}

	private static NrbfArray CreateMetadata (ImmutableArray<KeyValuePair<string, string>> metadata)
		=> new (METADATA_TYPE, metadata.Select (CreateMetadataItem));

	private static NrbfObject CreateMetadataItem (KeyValuePair<string, string> item)
		=> new (METADATA_TYPE, null, isValueType: true) {
			Members = {
				("key", item.Key),
				("value", item.Value),
			},
		};

	private static NrbfObject CreateLayer (PdnLayer layer, Size size, NrbfArray metadata)
	{
		int rowLength = size.Width * PIXEL_LENGTH;

		NrbfObject blendMode = new (PdnNames.LAYER_BLEND_MODE, data_library, isValueType: true) {
			Members = { ("value__", PdnNames.GetNumber (layer.BlendMode)) },
		};

		NrbfObject layerProperties = new (PdnNames.LAYER_PROPERTIES, data_library) {
			Members = {
				("name", layer.Name),
				("userMetadataItems", metadata),
				("visible", layer.IsVisible),
				("isBackground", layer.IsBackground),
				("opacity", layer.Opacity),
				("blendMode", blendMode),
			},
		};

		NrbfObject bitmapLayerProperties = new (PdnNames.BITMAP_LAYER_PROPERTIES, data_library) {
			Members = { ("blendOp", new NrbfObject (PdnNames.GetClassName (layer.BlendMode), data_library)) },
		};

		// The pixels follow after all objects.
		NrbfObject memory = new (PdnNames.MEMORY_BLOCK, core_library) {
			Members = {
				("length64", (long) rowLength * size.Height),
				("hasParent", false),
				("deferred", true),
			},
		};

		NrbfObject surface = new (PdnNames.SURFACE, core_library) {
			Members = {
				("width", size.Width),
				("height", size.Height),
				("stride", rowLength),
				("scan0", memory),
			},
		};

		return new NrbfObject (PdnNames.BITMAP_LAYER, data_library) {
			Members = {
				("properties", bitmapLayerProperties),
				("surface", surface),
				("Layer+isDisposed", false),
				("Layer+width", size.Width),
				("Layer+height", size.Height),
				("Layer+properties", layerProperties),
			},
		};
	}

	private static void WritePixels (Stream stream, ColorBgra[] pixels)
	{
		int totalLength = checked(pixels.Length * PIXEL_LENGTH);
		byte[][] chunks = new byte[(int) (((long) totalLength + CHUNK_LENGTH - 1) / CHUNK_LENGTH)][];

		Parallel.For (0, chunks.Length, i => {

			int start = i * CHUNK_LENGTH;
			int length = Math.Min (CHUNK_LENGTH, totalLength - start);

			using MemoryStream result = new ();

			using (GZipStream compressor = new (result, CompressionLevel.Optimal, leaveOpen: true))
				compressor.Write (MemoryMarshal.AsBytes (pixels.AsSpan ()).Slice (start, length));

			chunks[i] = result.ToArray ();
		});

		stream.WriteByte (0); // The parts are compressed.
		WriteNumber (stream, CHUNK_LENGTH);

		for (int i = 0; i < chunks.Length; i++) {
			WriteNumber (stream, i);
			WriteNumber (stream, chunks[i].Length);
			stream.Write (chunks[i]);
		}
	}

	private static void WriteNumber (Stream stream, int number)
	{
		Span<byte> bytes = stackalloc byte[4];
		BinaryPrimitives.WriteInt32BigEndian (bytes, number);
		stream.Write (bytes);
	}
}
