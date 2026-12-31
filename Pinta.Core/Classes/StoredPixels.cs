using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace Pinta.Core;

/// <summary>
/// Pixels that are rarely needed, for example the ones of an earlier state of the image.
/// They can be moved to a temporary file, so that they don't use any memory.
/// </summary>
public sealed class StoredPixels
{
	/// <summary>
	/// Small amounts of pixels always stay in memory, since the management of a file needs resources, too.
	/// </summary>
	public const int MinimumFileLength = 256 * 1024;

	private readonly object sync = new ();
	private readonly int length;
	private ColorBgra[]? pixels;
	private SafeFileHandle? file;

	public StoredPixels (ColorBgra[] pixels)
	{
		this.pixels = pixels;
		length = pixels.Length;
	}

	public bool IsInMemory {
		get {
			lock (sync)
				return pixels is not null;
		}
	}

	/// <summary>
	/// Returns the pixels, which are in memory afterwards. The array can be changed.
	/// </summary>
	public ColorBgra[] Load ()
	{
		lock (sync) {

			if (pixels is not null)
				return pixels;

			ColorBgra[] result = GC.AllocateUninitializedArray<ColorBgra> (length);
			Span<byte> bytes = MemoryMarshal.AsBytes (result.AsSpan ());
			long position = 0;

			while (!bytes.IsEmpty) {
				int count = RandomAccess.Read (file!, bytes, position);
				if (count == 0)
					throw new EndOfStreamException ("The temporary file of the history is incomplete.");
				bytes = bytes[count..];
				position += count;
			}

			file!.Dispose ();
			file = null;
			pixels = result;
			return result;
		}
	}

	/// <summary>
	/// Moves the pixels to a temporary file. They stay in memory if this isn't possible, for example if the disk is full.
	/// </summary>
	public void MoveToFile ()
	{
		lock (sync) {

			if (pixels is null || length < MinimumFileLength)
				return;

			SafeFileHandle? handle = null;

			try {
				handle = CreateFile ();
				RandomAccess.Write (handle, MemoryMarshal.AsBytes (pixels.AsSpan ()), 0);
				file = handle;
				pixels = null;
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException) {
				Console.Error.WriteLine ($"The history stays in memory: {e.Message}");
				handle?.Dispose ();
			}
		}
	}

	/// <inheritdoc cref="MoveToFile"/>
	/// <remarks>The work is done by a different thread, so that the user interface doesn't have to wait.</remarks>
	public Task MoveToFileAsync ()
		=> length < MinimumFileLength ? Task.CompletedTask : Task.Run (MoveToFile);

	private static SafeFileHandle CreateFile ()
	{
		// The cache folder is on a disk, whereas the folder for temporary files is often in memory.
		string? cache = GLib.Functions.GetUserCacheDir ();
		string folder = string.IsNullOrEmpty (cache) ? Path.GetTempPath () : cache;
		Directory.CreateDirectory (folder);

		string path = Path.Combine (folder, $"peters-paint-history-{Guid.NewGuid ():N}.tmp");

		SafeFileHandle handle = File.OpenHandle (
			path,
			FileMode.CreateNew,
			FileAccess.ReadWrite,
			FileShare.ReadWrite | FileShare.Delete,
			FileOptions.DeleteOnClose);

		// On Linux, a file without a name exists until it is closed, so that nothing is left behind even after a crash.
		if (OperatingSystem.IsLinux ())
			File.Delete (path);

		return handle;
	}
}
