using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

public enum ReferenceImageSource
{
	[Caption ("Image in Clipboard")]
	Clipboard,

	[Caption ("Layer Below")]
	LayerBelow,
}

/// <summary>
/// The images that can be combined with the current layer. They must be collected before an effect is rendered.
/// </summary>
/// <param name="Clipboard">Null if there is no image in the clipboard</param>
/// <param name="LayerBelow">Null if the current layer is the lowest one</param>
internal sealed record ReferenceImages (ImageSurface? Clipboard, ImageSurface? LayerBelow)
{
	public static async Task<ReferenceImages> CreateAsync (IWorkspaceService workspace)
	{
		using Gdk.Texture? texture = await GdkExtensions.GetDefaultClipboard ().ReadTextureAsync ();
		DocumentLayers layers = workspace.ActiveDocument.Layers;
		int index = layers.CurrentUserLayerIndex;

		return new (
			Clipboard: texture?.ToSurface (),
			LayerBelow: index > 0 ? layers[index - 1].Surface : null);
	}

	/// <summary>
	/// Collects the images. If there is none, this is explained in a message.
	/// </summary>
	public static async Task<ReferenceImages?> TryCreateAsync (IWorkspaceService workspace, IChromeService chrome)
	{
		ReferenceImages result = await CreateAsync (workspace);
		if (result.Clipboard is not null || result.LayerBelow is not null)
			return result;

		await chrome.ShowMessageDialog (
			chrome.MainWindow,
			Translations.GetString ("A second image is needed"),
			Translations.GetString ("Copy an image to the clipboard, or add a layer below the current one."));

		return null;
	}

	public ImageSurface? GetImage (ReferenceImageSource source)
		=> source == ReferenceImageSource.Clipboard ? Clipboard : LayerBelow;

	/// <returns>The requested source, or the other one if the requested one does not exist</returns>
	public ReferenceImageSource GetAvailableSource (ReferenceImageSource requested)
	{
		if (GetImage (requested) is not null)
			return requested;

		return requested == ReferenceImageSource.Clipboard ? ReferenceImageSource.LayerBelow : ReferenceImageSource.Clipboard;
	}
}
