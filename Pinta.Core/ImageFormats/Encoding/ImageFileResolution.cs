using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Pinta.Core;

/// <summary>
/// Reads and writes the resolution in files with the formats BMP, JPEG, PNG, TIFF, and WebP.
/// The libraries that decode and encode images don't support this for all formats.
/// </summary>
internal static class ImageFileResolution
{
	private const ushort TAG_X_RESOLUTION = 282;
	private const ushort TAG_Y_RESOLUTION = 283;
	private const ushort TAG_RESOLUTION_UNIT = 296;

	private const ushort TYPE_SHORT = 3;
	private const ushort TYPE_RATIONAL = 5;

	private const ushort UNIT_INCH = 2;
	private const ushort UNIT_CENTIMETER = 3;

	private const int IFD_ENTRY_SIZE = 12;

	/// <summary>
	/// The search is stopped after this number of parts, which only damaged files have.
	/// </summary>
	private const int MAXIMUM_PARTS = 10000;

	private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

	private enum FileFormat
	{
		Unknown,
		Bmp,
		Jpeg,
		Png,
		Tiff,
		WebP,
	}

	private static FileFormat GetFormat (ReadOnlySpan<byte> start)
	{
		if (start.StartsWith (PngSignature))
			return FileFormat.Png;
		if (start.StartsWith ((ReadOnlySpan<byte>) [0xFF, 0xD8, 0xFF]))
			return FileFormat.Jpeg;
		if (start.StartsWith ("II*\0"u8) || start.StartsWith ("MM\0*"u8))
			return FileFormat.Tiff;
		if (start.Length >= 12 && start.StartsWith ("RIFF"u8) && start[8..].StartsWith ("WEBP"u8))
			return FileFormat.WebP;
		if (start.StartsWith ("BM"u8))
			return FileFormat.Bmp;

		return FileFormat.Unknown;
	}

	#region Reading

	/// <returns>Null if the file doesn't contain a resolution, or if the format is not supported.</returns>
	public static ImageResolution? Read (Stream stream)
	{
		try {
			Span<byte> start = stackalloc byte[12];
			start = start[..stream.ReadAtLeast (start, start.Length, throwOnEndOfStream: false)];

			ImageResolution? result = GetFormat (start) switch {
				FileFormat.Bmp => ReadBmp (stream),
				FileFormat.Jpeg => ReadJpeg (stream),
				FileFormat.Png => ReadPng (stream),
				FileFormat.Tiff => ReadTiff (stream, 0),
				FileFormat.WebP => ReadWebP (stream),
				_ => null,
			};

			return result is { IsValid: true } ? result : null;

		} catch (IOException) {
			return null; // The file is incomplete, or an offset in it is wrong.
		}
	}

	/// <summary>
	/// Reads a part of the file, and continues after it.
	/// </summary>
	private static byte[] ReadBytes (Stream stream, long position, int count)
	{
		if (position < 0 || position + count > stream.Length)
			throw new EndOfStreamException ();

		byte[] result = new byte[count];
		stream.Seek (position, SeekOrigin.Begin);
		stream.ReadExactly (result);
		return result;
	}

	private static ImageResolution? ReadBmp (Stream stream)
	{
		byte[] header = ReadBytes (stream, 14, 28);

		// Older versions of the header don't have this value.
		return BinaryPrimitives.ReadUInt32LittleEndian (header) >= 40
			? ImageResolution.FromPixelsPerMeter (BinaryPrimitives.ReadInt32LittleEndian (header.AsSpan (24)))
			: null;
	}

	private static ImageResolution? ReadPng (Stream stream)
	{
		long position = PngSignature.Length;

		for (int i = 0; i < MAXIMUM_PARTS; i++) {

			ReadOnlySpan<byte> chunk = ReadBytes (stream, position, 8);
			uint length = BinaryPrimitives.ReadUInt32BigEndian (chunk);
			ReadOnlySpan<byte> type = chunk[4..];

			if (type.SequenceEqual ("IDAT"u8))
				return null;

			if (type.SequenceEqual ("pHYs"u8)) {
				byte[] content = ReadBytes (stream, position + 8, 9);
				return content[8] == 1
					? ImageResolution.FromPixelsPerMeter (BinaryPrimitives.ReadUInt32BigEndian (content))
					: null; // Only the shape of the pixels is known.
			}

			position += 12L + length;
		}

		return null;
	}

	private static ImageResolution? ReadJpeg (Stream stream)
	{
		ImageResolution? exifResolution = null;

		long position = 2;

		for (int i = 0; i < MAXIMUM_PARTS; i++) {

			byte[] segment = ReadBytes (stream, position, 4);

			// The marker can be preceded by additional bytes.
			if (segment[0] == 0xFF && segment[1] == 0xFF) {
				position++;
				continue;
			}

			// The information is always located before the pixels.
			if (segment[0] != 0xFF || segment[1] is 0xDA or 0xD9)
				return exifResolution;

			int length = BinaryPrimitives.ReadUInt16BigEndian (segment.AsSpan (2));

			if (segment[1] == 0xE0 && length >= 14) {

				byte[] content = ReadBytes (stream, position + 4, 12);

				if (content.AsSpan ().StartsWith ("JFIF\0"u8)) {
					int value = BinaryPrimitives.ReadUInt16BigEndian (content.AsSpan (8));
					ImageResolution? resolution = content[7] switch {
						1 => new ImageResolution (value, LengthUnit.Inch),
						2 => new ImageResolution (value, LengthUnit.Centimeter),
						_ => null,
					};
					if (resolution is { IsValid: true })
						return resolution;
				}
			}

			if (segment[1] == 0xE1 && length >= 16 && ReadBytes (stream, position + 4, 6).AsSpan ().SequenceEqual ("Exif\0\0"u8))
				exifResolution ??= ReadTiff (stream, position + 10);

			position += 2L + length;
		}

		return exifResolution;
	}

	private static ImageResolution? ReadWebP (Stream stream)
	{
		long position = 12;

		for (int i = 0; i < MAXIMUM_PARTS; i++) {

			ReadOnlySpan<byte> chunk = ReadBytes (stream, position, 8);
			uint length = BinaryPrimitives.ReadUInt32LittleEndian (chunk[4..]);

			if (chunk.StartsWith ("EXIF"u8)) {
				// Some programs write the same prefix as in JPEG files.
				bool hasPrefix = ReadBytes (stream, position + 8, 6).AsSpan ().SequenceEqual ("Exif\0\0"u8);
				return ReadTiff (stream, position + (hasPrefix ? 14 : 8));
			}

			position += 8L + length + length % 2;
		}

		return null;
	}

	/// <param name="start">Offsets in this structure are relative to this position.</param>
	private static ImageResolution? ReadTiff (Stream stream, long start)
	{
		byte[] header = ReadBytes (stream, start, 8);
		TiffNumbers numbers = new (header[0] == 'I');

		long position = start + numbers.ReadUInt32 (header.AsSpan (4));
		int count = numbers.ReadUInt16 (ReadBytes (stream, position, 2));
		byte[] entries = ReadBytes (stream, position + 2, count * IFD_ENTRY_SIZE);

		double? value = null;
		LengthUnit? unit = LengthUnit.Inch;

		for (int i = 0; i < count; i++) {

			ReadOnlySpan<byte> entry = entries.AsSpan (i * IFD_ENTRY_SIZE, IFD_ENTRY_SIZE);

			switch (numbers.ReadUInt16 (entry)) {
				case TAG_X_RESOLUTION:
					byte[] rational = ReadBytes (stream, start + numbers.ReadUInt32 (entry[8..]), 8);
					value = numbers.ReadUInt32 (rational) / (double) numbers.ReadUInt32 (rational.AsSpan (4));
					break;
				case TAG_RESOLUTION_UNIT:
					unit = GetUnit (numbers.ReadUInt16 (entry[8..]));
					break;
			}
		}

		// Without a unit, only the shape of the pixels is known.
		return value is double v && unit is LengthUnit u ? new ImageResolution (Math.Round (v, 4), u) : null;
	}

	private static LengthUnit? GetUnit (ushort number)
		=> number switch {
			UNIT_INCH => LengthUnit.Inch,
			UNIT_CENTIMETER => LengthUnit.Centimeter,
			_ => null,
		};

	#endregion

	#region Writing

	/// <returns>The same file with the resolution. If the format is not supported, the file isn't changed.</returns>
	public static byte[] Write (byte[] file, ImageResolution resolution)
	{
		if (!resolution.IsValid)
			return file;

		return GetFormat (file) switch {
			FileFormat.Bmp => WriteBmp (file, resolution),
			FileFormat.Jpeg => WriteJpeg (file, resolution),
			FileFormat.Png => WritePng (file, resolution),
			FileFormat.Tiff => WriteTiff (file, resolution),
			FileFormat.WebP => WriteWebP (file, resolution),
			_ => file,
		};
	}

	private static byte[] WriteBmp (byte[] file, ImageResolution resolution)
	{
		byte[] result = [.. file];
		int value = (int) Math.Round (resolution.PixelsPerMeter);

		if (BinaryPrimitives.ReadUInt32LittleEndian (file.AsSpan (14)) >= 40) {
			BinaryPrimitives.WriteInt32LittleEndian (result.AsSpan (38), value);
			BinaryPrimitives.WriteInt32LittleEndian (result.AsSpan (42), value);
		}

		return result;
	}

	private static byte[] WritePng (byte[] file, ImageResolution resolution)
	{
		using MemoryStream result = new (file.Length + 21);
		result.Write (file, 0, PngSignature.Length);

		for (int position = PngSignature.Length; position < file.Length;) {

			ReadOnlySpan<byte> type = file.AsSpan (position + 4, 4);
			int length = 12 + BinaryPrimitives.ReadInt32BigEndian (file.AsSpan (position));

			if (type.SequenceEqual ("IDAT"u8)) {
				result.Write (file.AsSpan (position));
				break;
			}

			if (!type.SequenceEqual ("pHYs"u8))
				result.Write (file, position, length);

			if (type.SequenceEqual ("IHDR"u8)) {
				byte[] content = new byte[9];
				uint value = (uint) Math.Round (resolution.PixelsPerMeter);
				BinaryPrimitives.WriteUInt32BigEndian (content, value);
				BinaryPrimitives.WriteUInt32BigEndian (content.AsSpan (4), value);
				content[8] = 1; // The unit is pixels per meter.
				PngEncoder.WriteChunk (result, "pHYs", content);
			}

			position += length;
		}

		return result.ToArray ();
	}

	private static byte[] WriteJpeg (byte[] file, ImageResolution resolution)
	{
		// The file can only contain whole numbers, so the unit with the smaller difference is used.
		double inches = resolution.GetPixelsPer (LengthUnit.Inch);
		double centimeters = resolution.GetPixelsPer (LengthUnit.Centimeter);
		bool usesCentimeters =
			Math.Round (centimeters) >= 1
			&& GetRoundingError (centimeters) < GetRoundingError (inches) - 1e-9
			|| inches > ushort.MaxValue;
		ushort value = (ushort) Math.Clamp (Math.Round (usesCentimeters ? centimeters : inches), 1, ushort.MaxValue);

		byte[] segment = [
			0xFF, 0xE0, 0, 16,
			.. "JFIF\0"u8,
			1, 1, // Version
			(byte) (usesCentimeters ? 2 : 1),
			(byte) (value >> 8), (byte) value,
			(byte) (value >> 8), (byte) value,
			0, 0, // No thumbnail
		];

		int end = 2;

		// The segment replaces an existing one, which is the first segment of the file.
		if (file.Length > 20 && file[3] == 0xE0 && file.AsSpan (6, 5).SequenceEqual ("JFIF\0"u8))
			end = 4 + BinaryPrimitives.ReadUInt16BigEndian (file.AsSpan (4));

		return [.. file.AsSpan (0, 2), .. segment, .. file.AsSpan (end)];

		static double GetRoundingError (double number)
			=> Math.Abs (number - Math.Round (number)) / number;
	}

	/// <summary>
	/// Adds a new list of all entries at the end of the file, because there is no space to change the existing list.
	/// </summary>
	private static byte[] WriteTiff (byte[] file, ImageResolution resolution)
	{
		TiffNumbers numbers = new (file[0] == 'I');

		int oldPosition = checked((int) numbers.ReadUInt32 (file.AsSpan (4)));
		int oldCount = numbers.ReadUInt16 (file.AsSpan (oldPosition));

		List<byte[]> entries = [];

		for (int i = 0; i < oldCount; i++) {
			byte[] entry = file.AsSpan (oldPosition + 2 + i * IFD_ENTRY_SIZE, IFD_ENTRY_SIZE).ToArray ();
			if (numbers.ReadUInt16 (entry) is not (TAG_X_RESOLUTION or TAG_Y_RESOLUTION or TAG_RESOLUTION_UNIT))
				entries.Add (entry);
		}

		uint nextDirectory = numbers.ReadUInt32 (file.AsSpan (oldPosition + 2 + oldCount * IFD_ENTRY_SIZE));

		int newPosition = file.Length + file.Length % 2; // It has to be an even number.
		byte[] directory = CreateTiffDirectory (numbers, entries, newPosition, nextDirectory, resolution);

		byte[] result = [.. file, .. new byte[newPosition - file.Length], .. directory];
		numbers.WriteUInt32 (result.AsSpan (4), (uint) newPosition);
		return result;
	}

	/// <param name="position">The position of the directory in the file</param>
	private static byte[] CreateTiffDirectory (TiffNumbers numbers, IEnumerable<byte[]> otherEntries, int position, uint nextDirectory, ImageResolution resolution)
	{
		int count = otherEntries.Count () + 3;
		int valuePosition = 2 + count * IFD_ENTRY_SIZE + 4;

		byte[] unit = CreateEntry (TAG_RESOLUTION_UNIT, TYPE_SHORT);
		numbers.WriteUInt16 (unit.AsSpan (8), resolution.Unit == LengthUnit.Inch ? UNIT_INCH : UNIT_CENTIMETER);

		byte[] x = CreateEntry (TAG_X_RESOLUTION, TYPE_RATIONAL);
		byte[] y = CreateEntry (TAG_Y_RESOLUTION, TYPE_RATIONAL);
		numbers.WriteUInt32 (x.AsSpan (8), (uint) (position + valuePosition));
		numbers.WriteUInt32 (y.AsSpan (8), (uint) (position + valuePosition));

		byte[] result = new byte[valuePosition + 8];
		numbers.WriteUInt16 (result, (ushort) count);

		int offset = 2;
		foreach (byte[] entry in otherEntries.Concat ([x, y, unit]).OrderBy (entry => numbers.ReadUInt16 (entry))) {
			entry.CopyTo (result, offset);
			offset += IFD_ENTRY_SIZE;
		}

		numbers.WriteUInt32 (result.AsSpan (offset), nextDirectory);

		var (numerator, denominator) = GetRational (resolution.Value);
		numbers.WriteUInt32 (result.AsSpan (valuePosition), numerator);
		numbers.WriteUInt32 (result.AsSpan (valuePosition + 4), denominator);

		return result;

		byte[] CreateEntry (ushort tag, ushort type)
		{
			byte[] entry = new byte[IFD_ENTRY_SIZE];
			numbers.WriteUInt16 (entry, tag);
			numbers.WriteUInt16 (entry.AsSpan (2), type);
			numbers.WriteUInt32 (entry.AsSpan (4), 1); // Number of values
			return entry;
		}
	}

	public static (uint Numerator, uint Denominator) GetRational (double value)
	{
		uint denominator = 1;
		while (denominator < 10000 && Math.Abs (value * denominator - Math.Round (value * denominator)) > 1e-6 * denominator)
			denominator *= 10;

		return ((uint) Math.Round (value * denominator), denominator);
	}

	/// <summary>
	/// Adds a chunk with the resolution. This is only possible in files with an extended header.
	/// </summary>
	private static byte[] WriteWebP (byte[] file, ImageResolution resolution)
	{
		const byte FLAG_EXIF = 0x08;
		const byte FLAG_ALPHA = 0x10;
		const int CHUNKS_START = 12;

		byte[] exif = [
			.. "II*\0"u8, 8, 0, 0, 0,
			.. CreateTiffDirectory (new TiffNumbers (IsLittleEndian: true), [], 8, 0, resolution),
		];

		using MemoryStream result = new (file.Length + 100);
		result.Write (file, 0, CHUNKS_START);

		ReadOnlySpan<byte> first = file.AsSpan (CHUNKS_START);
		byte[] header = new byte[10];
		int width, height;

		if (first.StartsWith ("VP8X"u8)) {
			first.Slice (8, 10).CopyTo (header);
		} else {
			if (first.StartsWith ("VP8L"u8)) {
				// 14 bits for each side, and one bit for the alpha channel
				uint properties = BinaryPrimitives.ReadUInt32LittleEndian (first[9..]);
				width = (int) (properties & 0x3FFF);
				height = (int) (properties >> 14 & 0x3FFF);
				if ((properties >> 28 & 1) != 0)
					header[0] |= FLAG_ALPHA;
			} else if (first.StartsWith ("VP8 "u8)) {
				width = (BinaryPrimitives.ReadUInt16LittleEndian (first[14..]) & 0x3FFF) - 1;
				height = (BinaryPrimitives.ReadUInt16LittleEndian (first[16..]) & 0x3FFF) - 1;
			} else {
				return file;
			}

			header[4] = (byte) width;
			header[5] = (byte) (width >> 8);
			header[7] = (byte) height;
			header[8] = (byte) (height >> 8);
		}

		header[0] |= FLAG_EXIF;
		WriteChunk ("VP8X"u8, header);

		for (int position = CHUNKS_START; position + 8 <= file.Length;) {
			int length = BinaryPrimitives.ReadInt32LittleEndian (file.AsSpan (position + 4));
			ReadOnlySpan<byte> type = file.AsSpan (position, 4);

			if (!type.SequenceEqual ("VP8X"u8) && !type.SequenceEqual ("EXIF"u8))
				WriteChunk (type, file.AsSpan (position + 8, length));

			position += 8 + length + length % 2;
		}

		WriteChunk ("EXIF"u8, exif);

		byte[] content = result.ToArray ();
		BinaryPrimitives.WriteInt32LittleEndian (content.AsSpan (4), content.Length - 8);
		return content;

		void WriteChunk (ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
		{
			Span<byte> length = stackalloc byte[4];
			BinaryPrimitives.WriteInt32LittleEndian (length, data.Length);
			result.Write (type);
			result.Write (length);
			result.Write (data);
			if (data.Length % 2 != 0)
				result.WriteByte (0);
		}
	}

	#endregion

	/// <summary>
	/// The first characters of a TIFF file determine the order of the bytes.
	/// </summary>
	private readonly record struct TiffNumbers (bool IsLittleEndian)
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
}
