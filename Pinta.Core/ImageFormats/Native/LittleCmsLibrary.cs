using System;
using System.Runtime.InteropServices;

namespace Pinta.Core;

/// <summary>
/// The library Little CMS, which converts colors from one color profile to another one.
/// </summary>
internal static partial class LittleCmsLibrary
{
	private const string LIBRARY_NAME = "lcms2";

	private const uint COLOR_SPACE_RGB = 0x52474220;

	/// <summary>
	/// Four channels with one byte in the order blue, green, red, alpha
	/// </summary>
	private const uint FORMAT_BGRA = 0x44499;

	private const uint INTENT_PERCEPTUAL = 0;
	private const uint FLAG_COPY_ALPHA = 0x04000000;

	static LittleCmsLibrary ()
	{
		NativeImportResolver.RegisterLibrary (
			LIBRARY_NAME,
			windowsLibraryName: "liblcms2-2.dll",
			linuxLibraryName: "liblcms2.so.2",
			osxLibraryName: "liblcms2.2.dylib");
	}

	public static bool IsAvailable
		=> NativeImportResolver.IsAvailable (LIBRARY_NAME);

	/// <summary>
	/// Converts colors to the color space sRGB, which is used for all images in the application.
	/// </summary>
	/// <param name="pixels">Colors with straight alpha</param>
	/// <returns>False if the profile is not valid, or if it is not a profile for red, green, and blue</returns>
	public static bool ConvertToSrgb (Span<ColorBgra> pixels, byte[] profile)
	{
		IntPtr source = cmsOpenProfileFromMem (profile, (uint) profile.Length);
		if (source == IntPtr.Zero)
			return false;

		IntPtr destination = cmsCreate_sRGBProfile ();
		IntPtr transform = IntPtr.Zero;

		try {
			if (cmsGetColorSpace (source) != COLOR_SPACE_RGB)
				return false;

			transform = cmsCreateTransform (source, FORMAT_BGRA, destination, FORMAT_BGRA, INTENT_PERCEPTUAL, FLAG_COPY_ALPHA);
			if (transform == IntPtr.Zero)
				return false;

			cmsDoTransform (transform, ref MemoryMarshal.GetReference (pixels), ref MemoryMarshal.GetReference (pixels), (uint) pixels.Length);
			return true;

		} finally {
			if (transform != IntPtr.Zero)
				cmsDeleteTransform (transform);
			cmsCloseProfile (destination);
			cmsCloseProfile (source);
		}
	}

	[LibraryImport (LIBRARY_NAME)]
	private static partial IntPtr cmsOpenProfileFromMem (byte[] data, uint length);

	[LibraryImport (LIBRARY_NAME)]
	private static partial IntPtr cmsCreate_sRGBProfile ();

	[LibraryImport (LIBRARY_NAME)]
	private static partial int cmsCloseProfile (IntPtr profile);

	[LibraryImport (LIBRARY_NAME)]
	private static partial uint cmsGetColorSpace (IntPtr profile);

	[LibraryImport (LIBRARY_NAME)]
	private static partial IntPtr cmsCreateTransform (IntPtr source, uint sourceFormat, IntPtr destination, uint destinationFormat, uint intent, uint flags);

	[LibraryImport (LIBRARY_NAME)]
	private static partial void cmsDeleteTransform (IntPtr transform);

	[LibraryImport (LIBRARY_NAME)]
	private static partial void cmsDoTransform (IntPtr transform, ref ColorBgra source, ref ColorBgra destination, uint count);
}
