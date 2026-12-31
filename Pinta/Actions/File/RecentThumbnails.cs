using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Pinta.Core;
using Pinta.Gui.Widgets;

namespace Pinta.Actions;

/// <summary>
/// Stores small pictures of the files that were used recently.
/// </summary>
internal sealed class RecentThumbnails
{
	private const string DIRECTORY = "recent-thumbnails";
	private const string EXTENSION = ".png";

	/// <summary>
	/// The icons of a menu are square. The size is higher than necessary, for screens with a high resolution.
	/// </summary>
	private const int SIZE = 2 * MenuIcons.THUMBNAIL_SIZE;

	private readonly string directory;

	public RecentThumbnails (string settingsDirectory)
	{
		directory = Path.Combine (settingsDirectory, DIRECTORY);
	}

	/// <summary>
	/// Creates the picture for a file that has just been opened or saved.
	/// </summary>
	public void Update (string uri, Document document)
	{
		try {
			Directory.CreateDirectory (directory);
			using Cairo.ImageSurface thumbnail = Draw (document);
			using GdkPixbuf.Pixbuf pixbuf = thumbnail.ToPixbuf ();
			File.WriteAllBytes (GetPath (uri), pixbuf.SaveToBuffer ("png"));
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or GLib.GException) {
			// The menu also works without the picture.
			Console.Error.WriteLine ($"Failed to store a thumbnail: {e.Message}");
		}
	}

	private static Cairo.ImageSurface Draw (Document document)
	{
		Size imageSize = document.ImageSize;

		// Small images are shown with their original size.
		double scale = Math.Min (1, SIZE / (double) Math.Max (imageSize.Width, imageSize.Height));

		Size size = new (
			Math.Max (1, (int) (imageSize.Width * scale)),
			Math.Max (1, (int) (imageSize.Height * scale)));

		CanvasRenderer renderer = new (PintaCore.LivePreview, PintaCore.Workspace, enableLivePreview: false);
		using Cairo.ImageSurface picture = CairoExtensions.CreateImageSurface (Cairo.Format.Argb32, size.Width, size.Height);
		renderer.Initialize (imageSize, size);
		renderer.Render (document.Layers.GetLayersToPaint (includeToolLayer: false).ToList (), picture, PointI.Zero);

		Cairo.ImageSurface result = CairoExtensions.CreateImageSurface (Cairo.Format.Argb32, SIZE, SIZE);
		using Cairo.Context g = new (result);
		g.SetSourceSurface (picture, (SIZE - size.Width) / 2, (SIZE - size.Height) / 2);
		g.Paint ();
		return result;
	}

	/// <returns>The picture, or null if there is none.</returns>
	public Gio.Icon? Load (string uri)
	{
		try {
			string path = GetPath (uri);

			// The menu can't contain the name of the file, because GTK would not notice that the content has changed.
			return File.Exists (path) ? Gio.BytesIcon.New (GLib.Bytes.New (File.ReadAllBytes (path))) : null;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return null;
		}
	}

	/// <summary>
	/// Deletes the pictures of all other files.
	/// </summary>
	public void KeepOnly (IEnumerable<string> uris)
	{
		if (!Directory.Exists (directory))
			return;

		HashSet<string> required = [.. uris.Select (GetPath)];

		try {
			foreach (string path in Directory.EnumerateFiles (directory, "*" + EXTENSION).Where (path => !required.Contains (path)).ToList ())
				File.Delete (path);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			Console.Error.WriteLine ($"Failed to delete a thumbnail: {e.Message}");
		}
	}

	private string GetPath (string uri)
		=> Path.Combine (directory, Convert.ToHexStringLower (SHA256.HashData (Encoding.UTF8.GetBytes (uri))) + EXTENSION);
}
