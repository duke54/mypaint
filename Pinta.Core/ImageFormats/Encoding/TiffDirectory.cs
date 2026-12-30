using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Pinta.Core;

/// <summary>
/// The first characters of a TIFF file determine the order of the bytes.
/// </summary>
internal readonly record struct TiffNumbers (bool IsLittleEndian)
{
	public ushort ReadUInt16 (ReadOnlySpan<byte> source)
		=> IsLittleEndian ? BinaryPrimitives.ReadUInt16LittleEndian (source) : BinaryPrimitives.ReadUInt16BigEndian (source);

	public uint ReadUInt32 (ReadOnlySpan<byte> source)
		=> IsLittleEndian ? BinaryPrimitives.ReadUInt32LittleEndian (source) : BinaryPrimitives.ReadUInt32BigEndian (source);

	public void WriteUInt16 (Span<byte> destination, ushort value)
	{
		if (IsLittleEndian)
			BinaryPrimitives.WriteUInt16LittleEndian (destination, value);
		else
			BinaryPrimitives.WriteUInt16BigEndian (destination, value);
	}

	public void WriteUInt32 (Span<byte> destination, uint value)
	{
		if (IsLittleEndian)
			BinaryPrimitives.WriteUInt32LittleEndian (destination, value);
		else
			BinaryPrimitives.WriteUInt32BigEndian (destination, value);
	}
}

/// <summary>
/// The first list of properties in a TIFF file. Other formats contain the same structure for metadata.
/// </summary>
internal sealed class TiffDirectory
{
	/// <summary>
	/// Tag, type, number of values, and the value or its position.
	/// </summary>
	public const int ENTRY_SIZE = 12;

	private readonly Stream stream;
	private readonly long start;
	private readonly Dictionary<ushort, byte[]> entries = [];

	public TiffNumbers Numbers { get; }

	/// <param name="start">Positions in this structure are relative to this position.</param>
	/// <exception cref="IOException">The structure is damaged.</exception>
	public TiffDirectory (Stream stream, long start)
	{
		this.stream = stream;
		this.start = start;

		byte[] header = ReadBytes (stream, start, 8);
		Numbers = new TiffNumbers (header[0] == 'I');

		long position = start + Numbers.ReadUInt32 (header.AsSpan (4));
		int count = Numbers.ReadUInt16 (ReadBytes (stream, position, 2));
		byte[] content = ReadBytes (stream, position + 2, count * ENTRY_SIZE);

		for (int i = 0; i < count; i++) {
			byte[] entry = content.AsSpan (i * ENTRY_SIZE, ENTRY_SIZE).ToArray ();
			entries[Numbers.ReadUInt16 (entry)] = entry;
		}
	}

	public ushort? GetUInt16 (ushort tag)
		=> entries.TryGetValue (tag, out byte[]? entry) ? Numbers.ReadUInt16 (entry.AsSpan (8)) : null;

	public double? GetRational (ushort tag)
	{
		if (!entries.TryGetValue (tag, out byte[]? entry))
			return null;

		byte[] rational = ReadBytes (stream, start + Numbers.ReadUInt32 (entry.AsSpan (8)), 8);
		return Numbers.ReadUInt32 (rational) / (double) Numbers.ReadUInt32 (rational.AsSpan (4));
	}

	/// <summary>
	/// Reads a value with more than 4 bytes.
	/// </summary>
	public byte[]? GetBytes (ushort tag)
	{
		if (!entries.TryGetValue (tag, out byte[]? entry))
			return null;

		uint count = Numbers.ReadUInt32 (entry.AsSpan (4));

		return count is > 4 and <= int.MaxValue
			? ReadBytes (stream, start + Numbers.ReadUInt32 (entry.AsSpan (8)), (int) count)
			: null;
	}

	/// <summary>
	/// Reads a part of the file, and continues after it.
	/// </summary>
	public static byte[] ReadBytes (Stream stream, long position, int count)
	{
		if (position < 0 || position + count > stream.Length)
			throw new EndOfStreamException ();

		byte[] result = new byte[count];
		stream.Seek (position, SeekOrigin.Begin);
		stream.ReadExactly (result);
		return result;
	}
}
