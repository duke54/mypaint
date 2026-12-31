using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// The selected area as an image, for effects that change the area next to its edge.
/// </summary>
internal static class SelectionMask
{
	/// <summary>
	/// Returns an image in which the selected pixels are opaque. Without a selection, all pixels are opaque.
	/// </summary>
	public static ImageSurface Create (Document document)
	{
		ImageSurface result = CairoExtensions.CreateImageSurface (Format.Argb32, document.ImageSize.Width, document.ImageSize.Height);
		using Context g = new (result);

		if (document.Selection.Visible)
			document.Selection.Clip (g);

		g.SetSourceColor (Color.White);
		g.Paint ();

		return result;
	}
}
