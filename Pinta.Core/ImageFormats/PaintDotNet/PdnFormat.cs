using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Cairo;
using GdkPixbuf;

namespace Pinta.Core;

/// <summary>
/// The file format of paint.net, which contains all layers with their properties.
/// </summary>
public sealed class PdnFormat : IImageImporter, IImageExporter
{
	private const string EXTENSION = "pdn";

	/// <summary>
	/// The name of the metadata item with the text or the shape of a layer. Paint.net ignores it.
	/// </summary>
	private const string CONTENT_KEY = "$user.PetersPaintContent";

	public Document Import (Gio.File file)
	{
		using GioStream fileStream = new (file.Read (cancellable: null));
		using BufferedStream stream = new (fileStream, 1 << 16);

		PdnImage image = PdnReader.Read (stream);

		Document document = new (
			PintaCore.Actions,
			PintaCore.Tools,
			PintaCore.Workspace,
			image.Size,
			file,
			EXTENSION) {
			Metadata = image.Metadata,
			Resolution = PdnResolution.Read (image.Metadata) ?? ImageResolution.Default,
		};

		foreach (PdnLayer source in image.Layers) {

			UserLayer layer = document.Layers.CreateLayer (source.Name);
			layer.Hidden = !source.IsVisible;
			layer.Opacity = source.Opacity / 255.0;
			layer.BlendMode = source.BlendMode;
			CopyPixels (source.Pixels, layer.Surface);

			if (LayerContent.Parse (source.Metadata.FirstOrDefault (item => item.Key == CONTENT_KEY).Value) is LayerContent content)
				layer.AddContent (content);

			document.Layers.Insert (layer, document.Layers.Count ());
		}

		return document;
	}

	private static void CopyPixels (ColorBgra[] pixels, ImageSurface destination)
	{
		int width = destination.Width;

		Parallel.For (0, destination.Height, y => {
			foreach (ref ColorBgra pixel in pixels.AsSpan (y * width, width))
				pixel = pixel.ToPremultipliedAlpha ();
		});

		pixels.CopyTo (destination.GetPixelData ());
		destination.MarkDirty ();
	}

	public void Export (Document document, Gio.File file, Gtk.Window parent)
	{
		PdnImage image = new (
			document.ImageSize,
			[.. document.Layers.UserLayers.Select ((layer, index) => CreateLayer (layer, isBackground: index == 0))],
			PdnResolution.Write (document.Metadata, document.Resolution));

		using ImageSurface flattened = document.GetFlattenedImage ();
		using Pixbuf flattenedPixbuf = flattened.ToPixbuf ();

		// An existing file is only replaced if the complete content could be created.
		using MemoryStream content = new ();
		PdnWriter.Write (content, image, Thumbnail.Create (flattenedPixbuf));

		using GioStream stream = new (file.Replace ());
		content.Position = 0;
		content.CopyTo (stream);
	}

	private static PdnLayer CreateLayer (UserLayer layer, bool isBackground)
		=> new (
			layer.Name,
			!layer.Hidden,
			isBackground,
			(byte) Math.Round (layer.Opacity * 255),
			PdnNames.Contains (layer.BlendMode) ? layer.BlendMode : BlendMode.Normal,
			PixelConversion.ToStraightAlpha (layer.Surface)) {
			Metadata = layer.FindContent () is LayerContentMatch match ? [new (CONTENT_KEY, match.Content.Serialize ())] : [],
		};

	public string? DescribeLoss (Document document)
	{
		IEnumerable<string> layers =
			document.Layers.UserLayers
			.Where (layer => !PdnNames.Contains (layer.BlendMode))
			.Select (layer => $"\u201C{layer.Name}\u201D");

		if (!layers.Any ())
			return null;

		// Translators: {0} is a list of layer names
		return Translations.GetString ("paint.net doesn't have the blend mode of these layers, so they will have the blend mode Normal in the file: {0}", string.Join (", ", layers));
	}
}
