using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Pinta.Core;

/// <summary>
/// The library libjxl, which creates JPEG XL files.
/// </summary>
internal static partial class JpegXlLibrary
{
	private const string LIBRARY_NAME = "jxl";
	private const string THREADS_LIBRARY_NAME = "jxl_threads";

	private const int STATUS_SUCCESS = 0;
	private const int STATUS_NEEDS_MORE_OUTPUT = 2;
	private const int SETTING_EFFORT = 0;
	private const int DATA_TYPE_UINT8 = 2;

	static JpegXlLibrary ()
	{
		NativeImportResolver.RegisterLibrary (
			LIBRARY_NAME,
			windowsLibraryName: "libjxl.dll",
			linuxLibraryName: "libjxl.so.0.11",
			osxLibraryName: "libjxl.0.11.dylib");

		NativeImportResolver.RegisterLibrary (
			THREADS_LIBRARY_NAME,
			windowsLibraryName: "libjxl_threads.dll",
			linuxLibraryName: "libjxl_threads.so.0.11",
			osxLibraryName: "libjxl_threads.0.11.dylib");
	}

	public static bool IsAvailable
		=> NativeImportResolver.IsAvailable (LIBRARY_NAME) && NativeImportResolver.IsAvailable (THREADS_LIBRARY_NAME);

	/// <param name="pixels">The bytes of the pixels, with 3 or 4 channels</param>
	/// <param name="quality">1 to 100, or null for a lossless image</param>
	/// <param name="effort">1 (fast) to 9 (small files)</param>
	public static unsafe byte[] Encode (byte[] pixels, Size size, bool hasAlpha, int? quality, int effort)
	{
		IntPtr encoder = JxlEncoderCreate (IntPtr.Zero);
		IntPtr threads = JxlThreadParallelRunnerCreate (IntPtr.Zero, (nuint) Environment.ProcessorCount);

		try {
			Check (JxlEncoderSetParallelRunner (encoder, NativeLibrary.GetExport (NativeImportResolver.Resolve (THREADS_LIBRARY_NAME, typeof (JpegXlLibrary).Assembly, null), "JxlThreadParallelRunner"), threads));

			BasicInfo info;
			JxlEncoderInitBasicInfo (&info);
			info.Width = (uint) size.Width;
			info.Height = (uint) size.Height;
			info.UsesOriginalProfile = quality is null ? 1 : 0;

			if (hasAlpha) {
				info.ExtraChannelCount = 1;
				info.AlphaBits = 8;
			}

			Check (JxlEncoderSetBasicInfo (encoder, &info));

			ColorEncoding color;
			JxlColorEncodingSetToSRGB (&color, isGray: 0);
			Check (JxlEncoderSetColorEncoding (encoder, &color));

			IntPtr settings = JxlEncoderFrameSettingsCreate (encoder, IntPtr.Zero);
			Check (JxlEncoderFrameSettingsSetOption (settings, SETTING_EFFORT, effort));

			if (quality is int value)
				Check (JxlEncoderSetFrameDistance (settings, JxlEncoderDistanceFromQuality (value)));
			else
				Check (JxlEncoderSetFrameLossless (settings, 1));

			PixelFormat format = new () {
				ChannelCount = hasAlpha ? 4u : 3u,
				DataType = DATA_TYPE_UINT8,
			};

			fixed (byte* data = pixels)
				Check (JxlEncoderAddImageFrame (settings, &format, data, (nuint) pixels.Length));

			JxlEncoderCloseInput (encoder);

			using MemoryStream output = new ();
			byte[] buffer = new byte[1 << 16];

			while (true) {

				int status;
				nuint remaining = (nuint) buffer.Length;

				fixed (byte* start = buffer) {
					byte* next = start;
					status = JxlEncoderProcessOutput (encoder, &next, &remaining);
				}

				output.Write (buffer, 0, buffer.Length - (int) remaining);

				if (status == STATUS_NEEDS_MORE_OUTPUT)
					continue;

				Check (status);
				return output.ToArray ();
			}

		} finally {
			JxlEncoderDestroy (encoder);
			JxlThreadParallelRunnerDestroy (threads);
		}

		void Check (int status)
		{
			if (status != STATUS_SUCCESS)
				throw new InvalidOperationException ($"The JPEG XL file could not be created (error {JxlEncoderGetError (encoder)}).");
		}
	}

	[StructLayout (LayoutKind.Sequential)]
	private struct BasicInfo
	{
		private readonly int have_container;
		public uint Width;
		public uint Height;
		private readonly uint bits_per_sample, exponent_bits_per_sample;
		private readonly float intensity_target, min_nits;
		private readonly int relative_to_max_display;
		private readonly float linear_below;
		public int UsesOriginalProfile;
		private readonly int have_preview, have_animation, orientation;
		private readonly uint color_channel_count;
		public uint ExtraChannelCount;
		public uint AlphaBits;
		private readonly uint alpha_exponent_bits;
		private readonly int alpha_premultiplied;
		private unsafe fixed uint preview[2];
		private unsafe fixed uint animation[4];
		private readonly uint intrinsic_width, intrinsic_height;
		private unsafe fixed byte padding[100];
	}

	[StructLayout (LayoutKind.Sequential)]
	private struct ColorEncoding
	{
		private readonly int color_space, white_point;
		private unsafe fixed double white_point_xy[2];
		private readonly int primaries;
		private unsafe fixed double primaries_xy[6];
		private readonly int transfer_function;
		private readonly double gamma;
		private readonly int rendering_intent;
	}

	[StructLayout (LayoutKind.Sequential)]
	private struct PixelFormat
	{
		public uint ChannelCount;
		public int DataType;
		private readonly int endianness;
		private readonly nuint align;
	}

	[LibraryImport (LIBRARY_NAME)]
	private static partial IntPtr JxlEncoderCreate (IntPtr memoryManager);

	[LibraryImport (LIBRARY_NAME)]
	private static partial void JxlEncoderDestroy (IntPtr encoder);

	[LibraryImport (LIBRARY_NAME)]
	private static partial int JxlEncoderGetError (IntPtr encoder);

	[LibraryImport (LIBRARY_NAME)]
	private static partial int JxlEncoderSetParallelRunner (IntPtr encoder, IntPtr runner, IntPtr runnerData);

	[LibraryImport (LIBRARY_NAME)]
	private static unsafe partial void JxlEncoderInitBasicInfo (BasicInfo* info);

	[LibraryImport (LIBRARY_NAME)]
	private static unsafe partial int JxlEncoderSetBasicInfo (IntPtr encoder, BasicInfo* info);

	[LibraryImport (LIBRARY_NAME)]
	private static unsafe partial void JxlColorEncodingSetToSRGB (ColorEncoding* encoding, int isGray);

	[LibraryImport (LIBRARY_NAME)]
	private static unsafe partial int JxlEncoderSetColorEncoding (IntPtr encoder, ColorEncoding* encoding);

	[LibraryImport (LIBRARY_NAME)]
	private static partial IntPtr JxlEncoderFrameSettingsCreate (IntPtr encoder, IntPtr source);

	[LibraryImport (LIBRARY_NAME)]
	private static partial int JxlEncoderFrameSettingsSetOption (IntPtr settings, int option, long value);

	[LibraryImport (LIBRARY_NAME)]
	private static partial float JxlEncoderDistanceFromQuality (float quality);

	[LibraryImport (LIBRARY_NAME)]
	private static partial int JxlEncoderSetFrameDistance (IntPtr settings, float distance);

	[LibraryImport (LIBRARY_NAME)]
	private static partial int JxlEncoderSetFrameLossless (IntPtr settings, int isLossless);

	[LibraryImport (LIBRARY_NAME)]
	private static unsafe partial int JxlEncoderAddImageFrame (IntPtr settings, PixelFormat* format, byte* pixels, nuint length);

	[LibraryImport (LIBRARY_NAME)]
	private static partial void JxlEncoderCloseInput (IntPtr encoder);

	[LibraryImport (LIBRARY_NAME)]
	private static unsafe partial int JxlEncoderProcessOutput (IntPtr encoder, byte** nextOutput, nuint* remaining);

	[LibraryImport (THREADS_LIBRARY_NAME)]
	private static partial IntPtr JxlThreadParallelRunnerCreate (IntPtr memoryManager, nuint threadCount);

	[LibraryImport (THREADS_LIBRARY_NAME)]
	private static partial void JxlThreadParallelRunnerDestroy (IntPtr runner);
}
