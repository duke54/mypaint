using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace Pinta.Core;

/// <summary>
/// Reads files with the format DirectDraw Surface, which is used for the textures of games. The six images of
/// cube maps are arranged like an unfolded cube. Only the first image of other files is read.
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

	/// <summary>
	/// The file contains the sides of a cube. The further bits are the sides, in the order of <see cref="CubeMap"/>.
	/// </summary>
	public const uint IS_CUBE_MAP = 0x200;
	public const uint HAS_ALL_FACES = 0xFC00;
	private const uint HAS_FIRST_FACE = 0x400;

	/// <summary>
	/// The equivalent of <see cref="IS_CUBE_MAP"/> in the extended header
	/// </summary>
	public const uint IS_CUBE_MAP_EXTENDED = 0x4;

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

			var (format, isPremultiplied, isCubeMap) = ReadFormat (stream, header);

			if (size.Width is < 1 or > MAXIMUM_LENGTH || size.Height is < 1 or > MAXIMUM_LENGTH)
				throw new InvalidDataException (Translations.GetString ("The DDS file is damaged."));

			ColorBgra[] pixels;

			if (isCubeMap && size.Width == size.Height) {
				uint faces = (uint) GetNumber (header, 112) & HAS_ALL_FACES;
				(size, pixels) = ReadCubeMap (stream, format, size, GetNumber (header, 28), faces == 0 ? HAS_ALL_FACES : faces);
			} else {
				pixels = ReadImage (stream, format, size);
			}

			if (isPremultiplied)
				foreach (ref ColorBgra pixel in pixels.AsSpan ())
					pixel = pixel.ToStraightAlpha ();

			return new Image (size, pixels);

		} catch (EndOfStreamException e) {
			throw new InvalidDataException (Translations.GetString ("The DDS file is damaged."), e);
		}
	}

	private static ColorBgra[] ReadImage (Stream stream, DdsPixelFormat format, Size size)
	{
		int rowLength = format.GetRowLength (size.Width);
		int rowCount = format.GetRowCount (size.Height);

		byte[] data = ReadBytes (stream, (long) rowLength * rowCount);
		ColorBgra[] pixels = new ColorBgra[size.Width * size.Height];

		Parallel.For (0, rowCount, row => format.DecodeRow (data.AsSpan (row * rowLength, rowLength), pixels, size, row));

		return pixels;
	}

	/// <param name="faces">The bits of the sides that the file contains</param>
	private static (Size Size, ColorBgra[] Pixels) ReadCubeMap (Stream stream, DdsPixelFormat format, Size faceSize, int levels, uint faces)
	{
		Size size = CubeMap.GetImageSize (faceSize.Width);

		if (size.Width > MAXIMUM_LENGTH)
			throw new InvalidDataException (Translations.GetString ("The cube map is too large."));

		// Each side is followed by its mip maps.
		long levelsLength = 0;
		for (int level = 1; level < Math.Min (levels, 16); level++) {
			int length = Math.Max (1, faceSize.Width >> level);
			levelsLength += (long) format.GetRowLength (length) * format.GetRowCount (length);
		}

		// The arrangement is only created after the first image was read, because the size is possibly wrong in damaged files.
		ColorBgra[]? pixels = null;
		uint remainingFaces = faces;

		for (int face = 0; face < CubeMap.FACE_COUNT; face++) {

			uint bit = HAS_FIRST_FACE << face;
			if ((faces & bit) == 0)
				continue;

			ColorBgra[] image = ReadImage (stream, format, faceSize);
			pixels ??= new ColorBgra[size.Width * size.Height];
			CubeMap.SetFace (pixels, size, face, image);

			remainingFaces &= ~bit;
			if (remainingFaces != 0)
				ReadBytes (stream, levelsLength);
		}

		return (size, pixels!);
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

	private static (DdsPixelFormat Format, bool IsPremultiplied, bool IsCubeMap) ReadFormat (Stream stream, byte[] header)
	{
		uint flags = (uint) GetNumber (header, 80);
		bool isCubeMap = (GetNumber (header, 112) & IS_CUBE_MAP) != 0;

		if ((flags & PIXELS_HAVE_CODE) != 0) {

			string code = Encoding.Latin1.GetString (header, 84, 4);

			if (code == "DX10") {
				byte[] extendedHeader = new byte[EXTENDED_HEADER_LENGTH];
				stream.ReadExactly (extendedHeader);

				uint number = (uint) GetNumber (extendedHeader, 0);
				bool isPremultiplied = ((uint) GetNumber (extendedHeader, 16) & 7) == ALPHA_IS_PREMULTIPLIED;

				isCubeMap |= ((uint) GetNumber (extendedHeader, 8) & IS_CUBE_MAP_EXTENDED) != 0;

				return (DdsPixelFormat.FromNumber (number) ?? throw NotSupported (number.ToString ()), isPremultiplied, isCubeMap);
			}

			return (
				DdsPixelFormat.FromCode (code) ?? throw NotSupported (code[0] < ' ' || code[1] < ' ' ? GetNumber (header, 84).ToString () : code),
				code is "DXT2" or "DXT4",
				isCubeMap);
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

		return (DdsPixelFormat.FromMasks (masks), false, isCubeMap);

		uint GetMask (int position)
			=> (uint) GetNumber (header, position) & uint.MaxValue >> 32 - bits;
	}

	private static InvalidDataException NotSupported (string format)
		// Translators: {0} is the identifier of a format, for example a number
		=> new (Translations.GetString ("The pixel format {0} of the DDS file is not supported.", format));
}
