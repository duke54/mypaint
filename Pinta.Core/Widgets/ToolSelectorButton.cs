using System;
using Pinta.Resources;

namespace Pinta.Core;

/// <summary>
/// Shows the current tool in the toolbar, and opens a list with all tools.
/// It is also useful if the Tools window is closed.
/// </summary>
internal sealed class ToolSelectorButton : Gtk.MenuButton
{
	private const int MAXIMUM_LIST_HEIGHT = 560;

	private readonly ToolManager tools;
	private readonly Gtk.Popover popover;
	private readonly Gtk.Image image;

	internal ToolSelectorButton (ToolManager tools)
	{
		this.tools = tools;

		image = new Gtk.Image ();
		popover = Gtk.Popover.New ();
		popover.OnClosed += (_, _) => ToolBarDropDownButton.FocusCanvas ();

		Popover = popover;
		AlwaysShowArrow = true;
		Child = image;

		// Add-ins can add tools at any time, so the list is created when it is opened.
		SetCreatePopupFunc (_ => popover.Child = CreateList ());
	}

	internal void ShowTool (BaseTool tool)
	{
		image.SetFromIconName (tool.Icon);
		TooltipText = tool.Name;
	}

	private Gtk.Widget CreateList ()
	{
		Gtk.Box list = Gtk.Box.New (Gtk.Orientation.Vertical, 0);

		foreach (BaseTool tool in tools)
			list.Append (CreateItem (tool));

		return new Gtk.ScrolledWindow {
			Child = list,
			HscrollbarPolicy = Gtk.PolicyType.Never,
			PropagateNaturalHeight = true,
			MaxContentHeight = MAXIMUM_LIST_HEIGHT,
		};
	}

	private Gtk.Button CreateItem (BaseTool tool)
	{
		Gtk.Label name = Gtk.Label.New (tool.Name);
		name.Xalign = 0;
		name.Hexpand = true;

		Gtk.Box content = Gtk.Box.New (Gtk.Orientation.Horizontal, 10);
		content.Append (Gtk.Image.NewFromIconName (tool.Icon));
		content.Append (name);

		if (tool.ShortcutKey != Gdk.Key.Invalid) {
			Gtk.Label shortcut = Gtk.Label.New (tool.ShortcutKey.ToUpper ().Name ());
			shortcut.AddCssClass (AdwaitaStyles.DimLabel);
			content.Append (shortcut);
		}

		Gtk.Button item = Gtk.Button.New ();
		item.Child = content;
		item.AddCssClass (AdwaitaStyles.Flat);
		item.AddCssClass (Styles.ToolListItem);

		if (tool == tools.CurrentTool)
			item.AddCssClass (Styles.Active);

		item.OnClicked += (_, _) => {
			popover.Popdown ();
			tools.SetCurrentTool (tool);
		};

		return item;
	}
}
