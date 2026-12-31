using System;
using System.Runtime.InteropServices;
using Pinta.Core;

namespace Pinta.Gui.Widgets;

/// <summary>
/// Gives GTK access to the pixels of an image without copying them. For large images, a copy after each
/// step of a brush stroke would take more time than the drawing itself.
/// </summary>
internal static partial class SharedSurfaceBytes
{
	private const string CAIRO_LIBRARY = "libcairo.so.2";
	private const string GLIB_LIBRARY = "libglib-2.0.so.0";
	private const int BYTES_PER_PIXEL = 4;

	/// <summary>
	/// The native function that releases the surface, or zero if the libraries have different names on this system.
	/// </summary>
	private static readonly IntPtr destroy_surface = FindDestroyFunction ();

	/// <summary>
	/// The bytes contain the current pixels, and also the pixels that are drawn later. The memory
	/// stays valid as long as the bytes are used, even if the surface is disposed before.
	/// </summary>
	/// <param name="area">A part of the surface. The rows still have the distance from <see cref="Cairo.ImageSurface.Stride"/>.</param>
	public static GLib.Bytes Create (Cairo.ImageSurface surface, RectangleI area)
	{
		surface.Flush ();

		int offset = area.Y * surface.Stride + area.X * BYTES_PER_PIXEL;
		int length = (area.Height - 1) * surface.Stride + area.Width * BYTES_PER_PIXEL;

		if (destroy_surface == IntPtr.Zero)
			return GLib.Bytes.New (surface.GetData ().Slice (offset, length));

		IntPtr surfaceHandle = surface.Handle.DangerousGetHandle ();
		IntPtr data = GetData (surfaceHandle) + offset;

		// The reference is released by the bytes.
		IntPtr reference = Reference (surfaceHandle);
		IntPtr bytes = NewBytes (data, (nuint) length, destroy_surface, reference);
		return new GLib.Bytes (new GLib.Internal.BytesOwnedHandle (bytes));
	}

	private static IntPtr FindDestroyFunction ()
	{
		if (!OperatingSystem.IsLinux ()
			|| !NativeLibrary.TryLoad (GLIB_LIBRARY, out _)
			|| !NativeLibrary.TryLoad (CAIRO_LIBRARY, out IntPtr cairo)
			|| !NativeLibrary.TryGetExport (cairo, "cairo_surface_destroy", out IntPtr result))
			return IntPtr.Zero;

		return result;
	}

	[LibraryImport (CAIRO_LIBRARY, EntryPoint = "cairo_image_surface_get_data")]
	private static partial IntPtr GetData (IntPtr surface);

	[LibraryImport (CAIRO_LIBRARY, EntryPoint = "cairo_surface_reference")]
	private static partial IntPtr Reference (IntPtr surface);

	[LibraryImport (GLIB_LIBRARY, EntryPoint = "g_bytes_new_with_free_func")]
	private static partial IntPtr NewBytes (IntPtr data, nuint size, IntPtr freeFunction, IntPtr userData);
}
