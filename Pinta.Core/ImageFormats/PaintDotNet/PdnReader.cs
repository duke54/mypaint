using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Formats.Nrbf;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Pinta.Core;

/// <summary>
/// Reads files of paint.net 3 and later versions.
///
/// A file consists of an XML header with a thumbnail, a serialized object graph with the properties
/// of the layers, and the compressed pixels of the layers.
/// </summary>
internal static class PdnReader
{
	private const int PIXEL_LENGTH = 4;

	/// <exception cref="InvalidDataException">The file is damaged, or the version isn't supported.</exception>
	public static PdnImage Read (Stream stream)
	{
		try {
			SkipHeader (stream);
			ClassRecord document = ReadObjects (stream);

			Size size = new (document.GetInt32 ("width"), document.GetInt32 ("height"));

			if (size.Width <= 0 || size.Height <= 0 || (long) size.Width * size.Height * PIXEL_LENGTH > Array.MaxLength)
				throw CreateException ($"invalid size {size.Width} x {size.Height}");

			// The pixels follow after all objects.
			ImmutableArray<PdnLayer>.Builder layers = ImmutableArray.CreateBuilder<PdnLayer> ();

			foreach (ClassRecord layer in GetLayers (document))
				layers.Add (ReadLayer (stream, layer, size));

			if (layers.Count == 0)
				throw CreateException ("no layers");

			return new PdnImage (size, layers.ToImmutable (), GetMetadata (document));

		} catch (Exception e) when (e is EndOfStreamException or not (IOException or InvalidDataException)) {
			// There are many ways how the structure can be wrong.
			throw new InvalidDataException (Translations.GetString ("The paint.net file is damaged."), e);
		}
	}

	private static InvalidDataException CreateException (string details)
		=> new (Translations.GetString ("The paint.net file is damaged.") + $" ({details})");

	private static void SkipHeader (Stream stream)
	{
		Span<byte> start = stackalloc byte[7];
		stream.ReadExactly (start);

		if (!start[..4].SequenceEqual ("PDN3"u8))
			throw new InvalidDataException (Translations.GetString ("This isn't a file of paint.net 3 or a later version."));

		// The header doesn't contain information that is missing in the other parts, except for the thumbnail.
		int length = start[4] | start[5] << 8 | start[6] << 16;
		stream.ReadExactly (new byte[length]);

		Span<byte> indicator = stackalloc byte[2];
		stream.ReadExactly (indicator);

		if (!indicator.SequenceEqual (new byte[] { 0, 1 }))
			throw new InvalidDataException (Translations.GetString ("Files of this paint.net version aren't supported."));
	}

	private static ClassRecord ReadObjects (Stream stream)
	{
		// This only reads the values. It doesn't create any objects with the types in the file, which would be a security risk.
		SerializationRecord root = NrbfDecoder.Decode (stream, leaveOpen: true);

		if (root is not ClassRecord document || document.TypeName.FullName != PdnNames.DOCUMENT)
			throw CreateException ($"unexpected type {root.TypeName.FullName}");

		return document;
	}

	private static IEnumerable<ClassRecord> GetLayers (ClassRecord document)
	{
		ClassRecord list = GetObject (document, "layers");
		int count = list.GetInt32 ("ArrayList+_size");

		// The array can be longer than the list.
		SerializationRecord?[] items = ((SZArrayRecord<SerializationRecord>) list.GetArrayRecord ("ArrayList+_items")!).GetArray ();

		if (count < 0 || count > items.Length)
			throw CreateException ("invalid number of layers");

		for (int i = 0; i < count; i++)
			yield return items[i] as ClassRecord ?? throw CreateException ("missing layer");
	}

	private static ClassRecord GetObject (ClassRecord parent, string name)
		=> parent.GetClassRecord (name) ?? throw CreateException ($"missing {name}");

	private static PdnLayer ReadLayer (Stream stream, ClassRecord layer, Size size)
	{
		ClassRecord properties = GetObject (layer, "Layer+properties");
		ClassRecord surface = GetObject (layer, "surface");
		ClassRecord memory = GetObject (surface, "scan0");

		int rowLength = size.Width * PIXEL_LENGTH;

		if (surface.GetInt32 ("width") != size.Width
			|| surface.GetInt32 ("height") != size.Height
			|| surface.GetInt32 ("stride") != rowLength
			|| memory.GetInt64 ("length64") != (long) rowLength * size.Height)
			throw CreateException ("invalid layer size");

		if (memory.GetBoolean ("hasParent") || !memory.GetBoolean ("deferred"))
			throw new InvalidDataException (Translations.GetString ("Files of this paint.net version aren't supported."));

		ColorBgra[] pixels = new ColorBgra[size.Width * size.Height];
		ReadPixels (stream, pixels);

		return new PdnLayer (
			properties.GetString ("name") ?? string.Empty,
			properties.GetBoolean ("visible"),
			properties.GetBoolean ("isBackground"),
			properties.GetByte ("opacity"),
			GetBlendMode (layer, properties),
			pixels) {
			Metadata = GetMetadata (properties),
		};
	}

	private static BlendMode GetBlendMode (ClassRecord layer, ClassRecord properties)
	{
		// Older versions only save the class of the blend mode.
		BlendMode? result =
			properties.HasMember ("blendMode")
			? PdnNames.GetBlendMode (GetObject (properties, "blendMode").GetInt32 ("value__"))
			: PdnNames.GetBlendMode (GetObject (GetObject (layer, "properties"), "blendOp").TypeName.FullName);

		return result ?? throw new InvalidDataException (Translations.GetString ("The blend mode of a layer isn't supported."));
	}

	/// <summary>
	/// The pixels are divided into parts, which are compressed separately. They can have any order.
	/// </summary>
	private static void ReadPixels (Stream stream, ColorBgra[] pixels)
	{
		bool isCompressed = stream.ReadByte () switch {
			0 => true,
			1 => false,
			_ => throw CreateException ("invalid compression"),
		};

		long totalLength = (long) pixels.Length * PIXEL_LENGTH;
		uint chunkLength = ReadNumber (stream);

		if (chunkLength == 0 || chunkLength > int.MaxValue)
			throw CreateException ("invalid length");

		byte[]?[] chunks = new byte[(int) ((totalLength + chunkLength - 1) / chunkLength)][];

		for (int i = 0; i < chunks.Length; i++) {

			uint number = ReadNumber (stream);
			uint length = ReadNumber (stream);

			if (number >= chunks.Length || chunks[number] is not null)
				throw CreateException ("invalid part number");

			// Compressed data can be slightly larger than the original data.
			if (length > 2L * chunkLength + 1024)
				throw CreateException ("invalid length");

			byte[] data = new byte[length];
			stream.ReadExactly (data);
			chunks[number] = data;
		}

		try {
			Parallel.For (0, chunks.Length, i => {

				long start = i * (long) chunkLength;
				int length = (int) Math.Min (chunkLength, totalLength - start);
				Span<byte> destination = MemoryMarshal.AsBytes (pixels.AsSpan ()).Slice ((int) start, length);

				using MemoryStream data = new (chunks[i]!);

				if (!isCompressed) {
					data.ReadExactly (destination);
					return;
				}

				using GZipStream decompressed = new (data, CompressionMode.Decompress);
				decompressed.ReadExactly (destination);
			});
		} catch (AggregateException e) {
			throw new InvalidDataException (Translations.GetString ("The paint.net file is damaged."), e);
		}
	}

	private static uint ReadNumber (Stream stream)
	{
		Span<byte> bytes = stackalloc byte[4];
		stream.ReadExactly (bytes);
		return BinaryPrimitives.ReadUInt32BigEndian (bytes);
	}

	private static ImmutableArray<KeyValuePair<string, string>> GetMetadata (ClassRecord parent)
	{
		if (!parent.HasMember ("userMetadataItems")
			|| parent.GetArrayRecord ("userMetadataItems") is not SZArrayRecord<SerializationRecord> items)
			return [];

		var result = ImmutableArray.CreateBuilder<KeyValuePair<string, string>> ();

		foreach (SerializationRecord? item in items.GetArray ())
			if (item is ClassRecord pair && pair.GetString ("key") is string key && pair.GetString ("value") is string value)
				result.Add (new (key, value));

		return result.ToImmutable ();
	}
}
