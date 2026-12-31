using System;
using System.Collections.Immutable;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using Cairo;

namespace Pinta.Core;

/// <summary>
/// Describes the recovery copy of an unsaved image.
/// </summary>
public sealed record RecoveryInfo
{
	/// <summary>
	/// The name of the image as shown to the user.
	/// </summary>
	public required string Name { get; init; }

	/// <summary>
	/// The file that belongs to the image, or null if it has never been saved.
	/// </summary>
	public string? FileUri { get; init; }
	public string? FileType { get; init; }

	public required int Width { get; init; }
	public required int Height { get; init; }
	public required double Resolution { get; init; }
	public required LengthUnit ResolutionUnit { get; init; }
	public required int CurrentLayer { get; init; }
	public required DateTime Time { get; init; }

	/// <summary>
	/// The layers from the bottom to the top.
	/// </summary>
	public required ImmutableArray<RecoveryLayerInfo> Layers { get; init; }
}

/// <param name="Content">The text or the shape of the layer, or null if there is none.</param>
public sealed record RecoveryLayerInfo (string Name, double Opacity, bool Hidden, BlendMode BlendMode, LayerContent? Content = null);

/// <summary>
/// The format of the recovery copies: a description, and the compressed pixels of all layers. The format is only
/// used on the same computer until the next start, so a high speed is more important than a small size.
/// </summary>
internal static class RecoveryFile
{
	private static ReadOnlySpan<byte> Signature => "PPRECOV1"u8;

	private const int MAXIMUM_DESCRIPTION_LENGTH = 10_000_000;
	private const int BYTES_PER_PIXEL = 4;

	/// <summary>
	/// Writes the layers one after another, so that they don't have to be in the memory at the same time.
	/// </summary>
	public sealed class Writer : IDisposable
	{
		private readonly FileStream file;
		private readonly DeflateStream pixels;

		public Writer (string path, RecoveryInfo info)
		{
			file = new FileStream (path, FileMode.Create, FileAccess.Write, FileShare.None);

			byte[] description = JsonSerializer.SerializeToUtf8Bytes (info);
			file.Write (Signature);
			file.Write (BitConverter.GetBytes (description.Length));
			file.Write (description);

			pixels = new DeflateStream (file, CompressionLevel.Fastest, leaveOpen: true);
		}

		public void AddLayer (ReadOnlySpan<byte> data)
			=> pixels.Write (data);

		/// <summary>
		/// Has to be called after the last layer.
		/// </summary>
		public void Complete ()
		{
			pixels.Dispose ();

			// The file also has to be complete if the computer loses power afterwards.
			file.Flush (flushToDisk: true);
		}

		public void Dispose ()
		{
			pixels.Dispose ();
			file.Dispose ();
		}
	}

	public static RecoveryInfo ReadInfo (string path)
	{
		using FileStream file = File.OpenRead (path);
		return ReadInfo (file);
	}

	private static RecoveryInfo ReadInfo (Stream stream)
	{
		Span<byte> signature = stackalloc byte[Signature.Length];
		stream.ReadExactly (signature);

		if (!signature.SequenceEqual (Signature))
			throw new InvalidDataException ("The file is not a recovery copy.");

		Span<byte> lengthBytes = stackalloc byte[sizeof (int)];
		stream.ReadExactly (lengthBytes);
		int length = BitConverter.ToInt32 (lengthBytes);

		if (length is <= 0 or > MAXIMUM_DESCRIPTION_LENGTH)
			throw new InvalidDataException ("The description has an invalid length.");

		byte[] description = new byte[length];
		stream.ReadExactly (description);

		RecoveryInfo info =
			JsonSerializer.Deserialize<RecoveryInfo> (description)
			?? throw new InvalidDataException ("The description is missing.");

		if (info.Width < 1 || info.Height < 1 || info.Layers.IsDefaultOrEmpty || info.CurrentLayer < 0 || info.CurrentLayer >= info.Layers.Length)
			throw new InvalidDataException ("The description is invalid.");

		return info;
	}

	/// <returns>The pixels of all layers.</returns>
	public static (RecoveryInfo Info, ImmutableArray<ImageSurface> Layers) Read (string path)
	{
		using FileStream file = File.OpenRead (path);
		RecoveryInfo info = ReadInfo (file);
		using DeflateStream pixels = new (file, CompressionMode.Decompress);

		var layers = ImmutableArray.CreateBuilder<ImageSurface> (info.Layers.Length);

		for (int i = 0; i < info.Layers.Length; i++) {
			ImageSurface surface = CairoExtensions.CreateImageSurface (Format.Argb32, info.Width, info.Height);
			surface.Flush ();
			pixels.ReadExactly (surface.GetData ()[..GetLength (info)]);
			surface.MarkDirty ();
			layers.Add (surface);
		}

		return (info, layers.MoveToImmutable ());
	}

	/// <summary>
	/// The number of bytes for one layer.
	/// </summary>
	public static int GetLength (RecoveryInfo info)
		=> checked(info.Width * info.Height * BYTES_PER_PIXEL);
}
