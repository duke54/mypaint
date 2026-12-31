namespace Pinta.Core;

partial class GtkExtensions
{
	/// <summary>
	/// Creates an image of a window with its current content. Open menus are not included.
	/// </summary>
	/// <returns>The image, or null if the window isn't visible</returns>
	public static Gdk.Texture? CreateScreenshot (this Gtk.Window window)
	{
		if (window.GetRenderer () is not Gsk.Renderer renderer)
			return null;

		Gtk.WidgetPaintable paintable = Gtk.WidgetPaintable.New (window);
		Gtk.Snapshot snapshot = Gtk.Snapshot.New ();
		paintable.Snapshot (snapshot, window.GetWidth (), window.GetHeight ());

		return snapshot.ToNode () is Gsk.RenderNode node
			? renderer.RenderTexture (node, null)
			: null;
	}
}
