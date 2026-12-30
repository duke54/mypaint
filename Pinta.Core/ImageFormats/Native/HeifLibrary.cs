using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace Pinta.Core;

/// <summary>
/// The library libheif, which creates HEIC and AVIF files.
/// </summary>
internal static partial class HeifLibrary
{
	private const string LIBRARY_NAME = "heif";

	private const int COLOR_SPACE_RGB = 1;
	private const int CHROMA_INTERLEAVED_RGB = 10;
	private const int CHROMA_INTERLEAVED_RGBA = 11;
	private const int CHANNEL_INTERLEAVED = 10;

	/// <summary>
	/// The colors aren't converted to brightness and color differences.
	/// </summary>
	private const ushort MATRIX_RGB = 0;

	/// <summary>
	/// The position of the output profile in the encoding options
	/// </summary>
	private const int OUTPUT_PROFILE_OFFSET = 8;
	private const int OUTPUT_PROFILE_VERSION = 4;

	static HeifLibrary ()
	{
		NativeImportResolver.RegisterLibrary (
			LIBRARY_NAME,
			windowsLibraryName: "libheif.dll",
			linuxLibraryName: "libheif.so.1",
			osxLibraryName: "libheif.1.dylib");
	}

	public enum Compression
	{
		Hevc = 1,
		Av1 = 4,
	}

	public static bool IsAvailable
		=> NativeImportResolver.IsAvailable (LIBRARY_NAME);

	/// <param name="pixels">The bytes of the pixels, with 3 or 4 channels</param>
	/// <param name="isPremultiplied">Whether the colors are multiplied by alpha</param>
	/// <param name="quality">0 to 100, or null for a lossless image</param>
	/// <param name="parameters">Additional parameters of the encoder. They are ignored if the encoder doesn't have them.</param>
	public static unsafe byte[] Encode (byte[] pixels, Size size, bool hasAlpha, bool isPremultiplied, Compression compression, int? quality, IEnumerable<KeyValuePair<string, string>> parameters)
	{
		// The encoders are loaded with the first call.
		heif_init (IntPtr.Zero);

		IntPtr context = heif_context_alloc ();
		IntPtr encoder = IntPtr.Zero;
		IntPtr image = IntPtr.Zero;
		IntPtr options = IntPtr.Zero;
		IntPtr profile = IntPtr.Zero;

		try {
			if (heif_context_get_encoder_for_format (context, (int) compression, out encoder).Code != 0)
				throw new InvalidOperationException (Translations.GetString ("The program library for creating files with this format is not installed."));

			int channels = hasAlpha ? 4 : 3;
			Check (heif_image_create (size.Width, size.Height, COLOR_SPACE_RGB, hasAlpha ? CHROMA_INTERLEAVED_RGBA : CHROMA_INTERLEAVED_RGB, out image));
			Check (heif_image_add_plane (image, CHANNEL_INTERLEAVED, size.Width, size.Height, 8));
			byte* plane = heif_image_get_plane (image, CHANNEL_INTERLEAVED, out int stride);

			for (int y = 0; y < size.Height; y++)
				pixels.AsSpan (y * size.Width * channels, size.Width * channels).CopyTo (new Span<byte> (plane + (nint) y * stride, stride));

			if (isPremultiplied)
				heif_image_set_premultiplied_alpha (image, 1);

			options = heif_encoding_options_alloc ();

			if (quality is int value) {
				Check (heif_encoder_set_lossless (encoder, 0));
				Check (heif_encoder_set_lossy_quality (encoder, value));
			} else {
				Check (heif_encoder_set_lossless (encoder, 1));

				if (Marshal.ReadByte (options) >= OUTPUT_PROFILE_VERSION) {
					profile = heif_nclx_color_profile_alloc ();
					Check (heif_nclx_color_profile_set_matrix_coefficients (profile, MATRIX_RGB));
					Marshal.WriteIntPtr (options, OUTPUT_PROFILE_OFFSET, profile);
				}
			}

			foreach (var (name, setting) in parameters)
				heif_encoder_set_parameter (encoder, name, setting);

			Check (heif_context_encode_image (context, image, encoder, options, out IntPtr handle));
			heif_image_handle_release (handle);

			using MemoryStream output = new ();

			Error Write (IntPtr context, byte* data, nuint length, IntPtr userData)
			{
				output.Write (new ReadOnlySpan<byte> (data, (int) length));
				return default;
			}

			WriteFunction write = Write;
			Writer writer = new () {
				Version = 1,
				Write = Marshal.GetFunctionPointerForDelegate (write),
			};

			Check (heif_context_write (context, &writer, IntPtr.Zero));
			GC.KeepAlive (write);

			return output.ToArray ();

		} finally {
			if (profile != IntPtr.Zero)
				heif_nclx_color_profile_free (profile);
			if (options != IntPtr.Zero)
				heif_encoding_options_free (options);
			if (image != IntPtr.Zero)
				heif_image_release (image);
			if (encoder != IntPtr.Zero)
				heif_encoder_release (encoder);
			heif_context_free (context);
		}
	}

	private static void Check (Error error)
	{
		if (error.Code != 0)
			throw new InvalidOperationException (Marshal.PtrToStringUTF8 (error.Message));
	}

	[StructLayout (LayoutKind.Sequential)]
	private struct Error
	{
		public int Code;
		public int Subcode;
		public IntPtr Message;
	}

	[UnmanagedFunctionPointer (CallingConvention.Cdecl)]
	private unsafe delegate Error WriteFunction (IntPtr context, byte* data, nuint length, IntPtr userData);

	[StructLayout (LayoutKind.Sequential)]
	private struct Writer
	{
		public int Version;
		public IntPtr Write;
	}

	[LibraryImport (LIBRARY_NAME)]
	private static partial Error heif_init (IntPtr parameters);

	[LibraryImport (LIBRARY_NAME)]
	private static partial IntPtr heif_context_alloc ();

	[LibraryImport (LIBRARY_NAME)]
	private static partial void heif_context_free (IntPtr context);

	[LibraryImport (LIBRARY_NAME)]
	private static partial Error heif_context_get_encoder_for_format (IntPtr context, int compression, out IntPtr encoder);

	[LibraryImport (LIBRARY_NAME)]
	private static partial void heif_encoder_release (IntPtr encoder);

	[LibraryImport (LIBRARY_NAME)]
	private static partial Error heif_encoder_set_lossless (IntPtr encoder, int isLossless);

	[LibraryImport (LIBRARY_NAME)]
	private static partial Error heif_encoder_set_lossy_quality (IntPtr encoder, int quality);

	[LibraryImport (LIBRARY_NAME, StringMarshalling = StringMarshalling.Utf8)]
	private static partial Error heif_encoder_set_parameter (IntPtr encoder, string name, string value);

	[LibraryImport (LIBRARY_NAME)]
	private static partial Error heif_image_create (int width, int height, int colorSpace, int chroma, out IntPtr image);

	[LibraryImport (LIBRARY_NAME)]
	private static partial void heif_image_release (IntPtr image);

	[LibraryImport (LIBRARY_NAME)]
	private static partial Error heif_image_add_plane (IntPtr image, int channel, int width, int height, int bitDepth);

	[LibraryImport (LIBRARY_NAME)]
	private static unsafe partial byte* heif_image_get_plane (IntPtr image, int channel, out int stride);

	[LibraryImport (LIBRARY_NAME)]
	private static partial void heif_image_set_premultiplied_alpha (IntPtr image, int isPremultiplied);

	[LibraryImport (LIBRARY_NAME)]
	private static partial IntPtr heif_encoding_options_alloc ();

	[LibraryImport (LIBRARY_NAME)]
	private static partial void heif_encoding_options_free (IntPtr options);

	[LibraryImport (LIBRARY_NAME)]
	private static partial IntPtr heif_nclx_color_profile_alloc ();

	[LibraryImport (LIBRARY_NAME)]
	private static partial void heif_nclx_color_profile_free (IntPtr profile);

	[LibraryImport (LIBRARY_NAME)]
	private static partial Error heif_nclx_color_profile_set_matrix_coefficients (IntPtr profile, ushort matrixCoefficients);

	[LibraryImport (LIBRARY_NAME)]
	private static partial Error heif_context_encode_image (IntPtr context, IntPtr image, IntPtr encoder, IntPtr options, out IntPtr handle);

	[LibraryImport (LIBRARY_NAME)]
	private static partial void heif_image_handle_release (IntPtr handle);

	[LibraryImport (LIBRARY_NAME)]
	private static unsafe partial Error heif_context_write (IntPtr context, Writer* writer, IntPtr userData);
}
