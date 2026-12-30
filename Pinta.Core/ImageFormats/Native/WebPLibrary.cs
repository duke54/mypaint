using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Pinta.Core;

/// <summary>
/// The library libwebp, which creates WebP files.
/// </summary>
internal static partial class WebPLibrary
{
	private const string LIBRARY_NAME = "webp";

	/// <summary>
	/// The largest width and height that the format supports.
	/// </summary>
	public const int MAXIMUM_LENGTH = 16383;

	private const int ENCODER_ABI_VERSION = 0x020F;

	static WebPLibrary ()
	{
		NativeImportResolver.RegisterLibrary (
			LIBRARY_NAME,
			windowsLibraryName: "libwebp-7.dll",
			linuxLibraryName: "libwebp.so.7",
			osxLibraryName: "libwebp.7.dylib");
	}

	public static bool IsAvailable
		=> NativeImportResolver.IsAvailable (LIBRARY_NAME);

	/// <summary>
	/// Settings that are optimized for the content of an image.
	/// </summary>
	public enum Preset
	{
		Default,
		Picture,
		Photo,
		Drawing,
		Icon,
		Text,
	}

	/// <param name="pixels">Colors with straight alpha</param>
	/// <param name="quality">0 to 100. For lossless images, only the time and the size of the file depend on it.</param>
	/// <param name="effort">0 (fast) to 6 (small files)</param>
	public static unsafe byte[] Encode (ColorBgra[] pixels, Size size, Preset preset, int quality, int effort, bool isLossless, CancellationToken cancellation)
	{
		if (size.Width > MAXIMUM_LENGTH || size.Height > MAXIMUM_LENGTH)
			// Translators: {0} is the number of pixels
			throw new InvalidOperationException (Translations.GetString ("The width and the height of WebP files can't be larger than {0} pixels.", MAXIMUM_LENGTH));

		Config config;
		Picture picture;

		if (WebPConfigInitInternal (&config, (int) preset, quality, ENCODER_ABI_VERSION) == 0 || WebPPictureInitInternal (&picture, ENCODER_ABI_VERSION) == 0)
			throw new InvalidOperationException ("The version of the library libwebp is not supported.");

		config.Method = effort;
		config.IsLossless = isLossless ? 1 : 0;
		config.UsesThreads = 1;

		picture.UsesArgb = isLossless ? 1 : 0;
		picture.Width = size.Width;
		picture.Height = size.Height;

		using MemoryStream output = new ();

		int Write (byte* data, nuint length, IntPtr picture)
		{
			output.Write (new ReadOnlySpan<byte> (data, (int) length));
			return 1;
		}

		int ReportProgress (int percent, IntPtr picture)
			=> cancellation.IsCancellationRequested ? 0 : 1;

		WriteFunction writer = Write;
		ProgressFunction progress = ReportProgress;
		picture.Writer = Marshal.GetFunctionPointerForDelegate (writer);
		picture.ProgressHook = Marshal.GetFunctionPointerForDelegate (progress);

		try {
			fixed (ColorBgra* data = pixels) {
				bool isSuccessful =
					WebPPictureImportBGRA (&picture, (byte*) data, 4 * size.Width) != 0
					&& WebPEncode (&config, &picture) != 0;

				cancellation.ThrowIfCancellationRequested ();

				if (!isSuccessful)
					throw new InvalidOperationException ($"The WebP file could not be created (error {picture.ErrorCode}).");
			}
		} finally {
			WebPPictureFree (&picture);
			GC.KeepAlive (writer);
			GC.KeepAlive (progress);
		}

		return output.ToArray ();
	}

	[UnmanagedFunctionPointer (CallingConvention.Cdecl)]
	private unsafe delegate int WriteFunction (byte* data, nuint length, IntPtr picture);

	[UnmanagedFunctionPointer (CallingConvention.Cdecl)]
	private delegate int ProgressFunction (int percent, IntPtr picture);

	[StructLayout (LayoutKind.Sequential)]
	private struct Config
	{
		public int IsLossless;
		public float Quality;
		public int Method;
		private unsafe fixed int unused_1[18];
		public int UsesThreads;
		private unsafe fixed int unused_2[7];
	}

	[StructLayout (LayoutKind.Sequential)]
	private struct Picture
	{
		public int UsesArgb;
		private readonly int color_space;
		public int Width;
		public int Height;
		private readonly IntPtr y, u, v;
		private readonly int y_stride, uv_stride;
		private readonly IntPtr alpha;
		private readonly int alpha_stride;
		private unsafe fixed uint padding_1[2];
		private readonly IntPtr argb;
		private readonly int argb_stride;
		private unsafe fixed uint padding_2[3];
		public IntPtr Writer;
		private readonly IntPtr custom_pointer;
		private readonly int extra_info_type;
		private readonly IntPtr extra_info;
		private readonly IntPtr statistics;
		public readonly int ErrorCode;
		public IntPtr ProgressHook;
		private readonly IntPtr user_data;
		private unsafe fixed uint padding_3[3];
		private readonly IntPtr padding_4, padding_5;
		private unsafe fixed uint padding_6[8];
		private readonly IntPtr memory, memory_argb;
		private readonly IntPtr padding_7, padding_8;
	}

	[LibraryImport (LIBRARY_NAME)]
	private static unsafe partial int WebPConfigInitInternal (Config* config, int preset, float quality, int version);

	[LibraryImport (LIBRARY_NAME)]
	private static unsafe partial int WebPPictureInitInternal (Picture* picture, int version);

	[LibraryImport (LIBRARY_NAME)]
	private static unsafe partial int WebPPictureImportBGRA (Picture* picture, byte* pixels, int stride);

	[LibraryImport (LIBRARY_NAME)]
	private static unsafe partial int WebPEncode (Config* config, Picture* picture);

	[LibraryImport (LIBRARY_NAME)]
	private static unsafe partial void WebPPictureFree (Picture* picture);
}
