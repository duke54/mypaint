//
// GdkPixbufFormat.cs
//
// Author:
//       Maia Kozheva <sikon@ubuntu.com>
//
// Copyright (c) 2010 Maia Kozheva <sikon@ubuntu.com>
//
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in
// all copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
// THE SOFTWARE.

using System;
using System.IO;
using Cairo;
using GdkPixbuf;

namespace Pinta.Core;

public class GdkPixbufFormat : IImageImporter, IImageExporter
{
	private readonly string filetype;
	private readonly bool supports_alpha;

	public GdkPixbufFormat (string filetype, bool supportsAlpha = true)
	{
		this.filetype = filetype;
		this.supports_alpha = supportsAlpha;
	}

	public Document Import (Gio.File file)
	{
		using Pixbuf streamBuffer = ReadPixbuf (file);
		using Pixbuf effectiveBuffer = streamBuffer.ApplyEmbeddedOrientation () ?? streamBuffer;

		Size imageSize = new (effectiveBuffer.Width, effectiveBuffer.Height);

		var (resolution, colorProfile) = ReadMetadata (file);

		Document newDocument = new (
			PintaCore.Actions,
			PintaCore.Tools,
			PintaCore.Workspace,
			imageSize,
			file,
			filetype) {
			Resolution = resolution ?? ImageResolution.Default,
		};

		Layer layer = newDocument.Layers.AddNewLayer (Translations.GetString ("Background"));

		using Context g = new (layer.Surface);

		g.DrawPixbuf (effectiveBuffer, PointD.Zero);

		if (colorProfile is not null)
			TiffColorProfile.ConvertToSrgb (layer.Surface, colorProfile);

		return newDocument;
	}

	private static Pixbuf ReadPixbuf (Gio.File file)
	{
		// Handle any EXIF orientation flags
		using Gio.FileInputStream fs = file.Read (cancellable: null);
		try {
			return Pixbuf.NewFromStream (fs, cancellable: null)!; // NRT: only nullable when an error is thrown
		} finally {
			fs.Close (null);
		}
	}

	private static (ImageResolution? Resolution, byte[]? ColorProfile) ReadMetadata (Gio.File file)
	{
		try {
			using GioStream fileStream = new (file.Read (cancellable: null));
			using BufferedStream stream = new (fileStream);
			return (ImageFileResolution.Read (stream), TiffColorProfile.Read (stream));
		} catch (Exception e) when (e is GLib.GException or NotSupportedException) {
			return default; // The image itself could be loaded, so this is not a problem.
		}
	}

	public void Export (
		Document document,
		Gio.File file,
		Gtk.Window parent)
	{
		using ImageSurface flattenedImage = document.GetFlattenedImage ();
		// Note that some pixbuf formats will throw an error when saving an RGBA pixbuf
		// if the image format doesn't actually store alpha
		// (e.g. glycin does this for JPEG - bug #1774)
		using Pixbuf pb = flattenedImage.ToPixbuf (includeAlpha: supports_alpha);

		// An existing file must not be changed if the image can't be encoded,
		// e.g. because it is too large for an icon.
		byte[] data = pb.SaveToBuffer (filetype);
		ConfigurableExporter.WriteFile (file, data, document.Resolution);
	}
}
