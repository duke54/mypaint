using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace Pinta.Core;

/// <summary>
/// Reads the first image of files with the format DirectDraw Surface, which is used for the textures of games.
/// The format is described at https://learn.microsoft.com/windows/win32/direct3ddds/dx-graphics-dds-pguide
/// </summary>
internal static class DdsReader
{
	public const int HEADER_LENGTH = 128;
	public const int EXTENDED_HEADER_LENGTH = 20;

	public const uint PIXELS_HAVE_ALPHA = 0x1;
	public const uint PIXELS_ONLY_HAVE_ALPHA = 0x2;
	public const uint PIXELS_HAVE_CODE = 0x4;
	public const uint PIXELS_ARE_GRAY = 0x20000;
	public const uint PIXELS_ARE_SIGNED = 0x80000;

	private const uint ALPHA_IS_PREMULTIPLIED = 2;

	private const int MAXIMUM_LENGTH = 32767; // The largest size of surfaces in Cairo

	/// <param name="Pixels">Colors with straight alpha</param>
	public sealed record Image (Size Size, ColorBgra[] Pixels);

	/// <exception cref="InvalidDataException">The file is damaged, or its format is not supported.</exception>
	public static Image Read (Stream stream)
	{
		try {
			byte[] header = new byte[HEADER_LENGTH];
			stream.ReadExactly (header);

			if (!header.AsSpan ().StartsWith ("DDS "u8))
				throw new InvalidDataException (Translations.GetString ("The file is not a DDS file."));

			Size size = new (
				Width: GetNumber (header, 16),
				Height: GetNumber (header, 12));

			var (format, isPremultiplied) = ReadFormat (stream, header);

			if (size.Width is < 1 or > MAXIMUM_LENGTH || size.Height is < 1 or > MAXIMUM_LENGTH)
				throw new InvalidDataException (Translations.GetString ("The DDS file is damaged."));

			int rowLength = format.GetRowLength (size.Width);
			int rowCount = format.GetRowCount (size.Height);

			byte[] data = ReadBytes (stream, (long) rowLength * rowCount);
			ColorBgra[] pixels = new ColorBgra[size.Width * size.Height];

			Parallel.For (0, rowCount, row => format.DecodeRow (data.AsSpan (row * rowLength, rowLength), pixels, size, row));

			if (isPremultiplied)
				foreach (ref ColorBgra pixel in pixels.AsSpan ())
					pixel = pixel.ToStraightAlpha ();

			return new Image (size, pixels);

		} catch (EndOfStreamException e) {
			throw new InvalidDataException (Translations.GetString ("The DDS file is damaged."), e);
		}
	}

	private static byte[] ReadBytes (Stream stream, long count)
	{
		if (count > Array.MaxLength || stream.CanSeek && count > stream.Length - stream.Position)
			throw new EndOfStreamException ();

		byte[] result = new byte[count];
		stream.ReadExactly (result);
		return result;
	}

	private static int GetNumber (byte[] data, int position)
		=> BinaryPrimitives.ReadInt32LittleEndian (data.AsSpan (position));

	private static (DdsPixelFormat Format, bool IsPremultiplied) ReadFormat (Stream stream, byte[] header)
	{
		uint flags = (uint) GetNumber (header, 80);

		if ((flags & PIXELS_HAVE_CODE) != 0) {

			string code = Encoding.Latin1.GetString (header, 84, 4);

			if (code == "DX10") {
				byte[] extendedHeader = new byte[EXTENDED_HEADER_LENGTH];
				stream.ReadExactly (extendedHeader);

				uint number = (uint) GetNumber (extendedHeader, 0);
				bool isPremultiplied = ((uint) GetNumber (extendedHeader, 16) & 7) == ALPHA_IS_PREMULTIPLIED;

				return (DdsPixelFormat.FromNumber (number) ?? throw NotSupported (number.ToString ()), isPremultiplied);
			}

			return (
				DdsPixelFormat.FromCode (code) ?? throw NotSupported (code[0] < ' ' || code[1] < ' ' ? GetNumber (header, 84).ToString () : code),
				code is "DXT2" or "DXT4");
		}

		int bits = GetNumber (header, 88);

		if (bits is not (8 or 16 or 24 or 32))
			throw NotSupported (bits.ToString ());

		bool isGray = (flags & PIXELS_ARE_GRAY) != 0;
		bool onlyHasAlpha = (flags & PIXELS_ONLY_HAVE_ALPHA) != 0;
		bool hasAlpha = onlyHasAlpha || (flags & PIXELS_HAVE_ALPHA) != 0;

		DdsMasks masks = new (
			bits,
			Red: onlyHasAlpha ? 0 : GetMask (92),
			Green: onlyHasAlpha ? 0 : GetMask (96),
			Blue: onlyHasAlpha ? 0 : GetMask (100),
			Alpha: hasAlpha ? GetMask (104) : 0) {
			IsGray = isGray,
			IsSigned = (flags & PIXELS_ARE_SIGNED) != 0,
		};

		// Some programs write wrong masks for grayscale images.
		if (isGray && masks.Red == 0)
			masks = masks with { Red = 0xFF };

		return (DdsPixelFormat.FromMasks (masks), false);

		uint GetMask (int position)
			=> (uint) GetNumber (header, position) & uint.MaxValue >> 32 - bits;
	}

	private static InvalidDataException NotSupported (string format)
		// Translators: {0} is the identifier of a format, for example a number
		=> new (Translations.GetString ("The pixel format {0} of the DDS file is not supported.", format));
}
