using System.Collections.Generic;
using System.Linq;

namespace Pinta.Core;

/// <summary>
/// Shows icons in the menus. GTK hides the icon of a menu item that has a text, although its buttons are
/// able to show both. Therefore, the images are made visible again before a menu is opened.
/// </summary>
public static class MenuIcons
{
	private const string BUTTON_NAME = "modelbutton";
	private const int ICON_SIZE = 16;
	private const int ICON_MARGIN = 8;

	/// <summary>
	/// The size of an icon that shows the content of a file.
	/// </summary>
	public const int THUMBNAIL_SIZE = 40;

	/// <summary>
	/// Shows the icons in all menus of a menu bar.
	/// </summary>
	public static void Enable (Gtk.PopoverMenuBar menuBar)
	{
		foreach (Gtk.Widget item in GetChildren (menuBar))
			foreach (Gtk.PopoverMenu popover in GetChildren (item).OfType<Gtk.PopoverMenu> ())
				Enable (popover);
	}

	/// <summary>
	/// Shows the icons in a menu and in its submenus.
	/// </summary>
	public static void Enable (Gtk.PopoverMenu popover)
	{
		// The content of the menu can be different each time.
		popover.OnMap += (_, _) => ShowIcons (popover);
	}

	/// <summary>
	/// Shows the icons in the menu of a button.
	/// </summary>
	public static void Enable (Gtk.MenuButton button)
	{
		if (button.GetPopover () is Gtk.PopoverMenu popover)
			Enable (popover);
	}

	private static void ShowIcons (Gtk.PopoverMenu popover)
	{
		List<Gtk.Widget> buttons = [];
		List<Gtk.PopoverMenu> submenus = [];

		foreach (Gtk.Widget child in GetChildren (popover))
			FindButtons (child, buttons, submenus);

		List<Gtk.Image?> images = [.. buttons.Select (FindImage)];
		int size = images.Any (IsThumbnail) ? THUMBNAIL_SIZE : ICON_SIZE;

		for (int i = 0; i < buttons.Count && images.Any (image => image is not null); i++) {

			if (images[i] is Gtk.Image image) {
				image.PixelSize = IsThumbnail (image) ? THUMBNAIL_SIZE : ICON_SIZE;
				image.MarginEnd = ICON_MARGIN + size - image.PixelSize;
				image.Visible = true;
			} else if (GetChildren (buttons[i]).OfType<Gtk.Label> ().FirstOrDefault () is Gtk.Label label) {
				// The texts are aligned if only some of the items have an icon.
				label.MarginStart = size + ICON_MARGIN;
			}
		}

		foreach (Gtk.PopoverMenu submenu in submenus)
			ShowIcons (submenu);
	}

	private static void FindButtons (Gtk.Widget widget, List<Gtk.Widget> buttons, List<Gtk.PopoverMenu> submenus)
	{
		if (widget is Gtk.PopoverMenu submenu) {
			submenus.Add (submenu);
			return;
		}

		if (widget.GetCssName () == BUTTON_NAME)
			buttons.Add (widget);

		foreach (Gtk.Widget child in GetChildren (widget))
			FindButtons (child, buttons, submenus);
	}

	/// <returns>The widget for the icon, or null if the menu item doesn't have an icon.</returns>
	private static Gtk.Image? FindImage (Gtk.Widget button)
		=> GetChildren (button).OfType<Gtk.Image> ().FirstOrDefault (image => image.GetStorageType () != Gtk.ImageType.Empty);

	private static bool IsThumbnail (Gtk.Image? image)
		=> image?.GetGicon () is Gio.BytesIcon;

	private static IEnumerable<Gtk.Widget> GetChildren (Gtk.Widget parent)
	{
		for (Gtk.Widget? child = parent.GetFirstChild (); child is not null; child = child.GetNextSibling ())
			yield return child;
	}
}
