using System.Collections.Immutable;
using System.Linq;
using Pinta.Core;

namespace Pinta.Gui.Widgets;

/// <summary>
/// The buttons for the tools, which are arranged in two columns.
/// </summary>
public sealed class ToolBoxWidget : Gtk.Box
{
	private const int COLUMNS = 2;

	private readonly ToolManager tools;

	private Gtk.Grid grid = Gtk.Grid.New ();

	public ToolBoxWidget (ToolManager tools)
	{
		this.tools = tools;

		tools.ToolAdded += (_, _) => Update ();
		tools.ToolRemoved += (_, _) => Update ();

		Halign = Gtk.Align.Center;
		Append (grid);
		Update ();
	}

	private void Update ()
	{
		foreach (BaseTool tool in tools)
			if (tool.ToolItem.Parent is Gtk.Grid parent)
				parent.Remove (tool.ToolItem);

		Remove (grid);

		grid = Gtk.Grid.New ();
		Append (grid);

		ImmutableArray<BaseTool> visibleTools = [.. tools.Where (tool => tool.IsShownInToolBox)];

		for (int i = 0; i < visibleTools.Length; i++) {

			ToolBoxButton button = visibleTools[i].ToolItem;

			// A single tool in the last row is centered.
			bool isCentered = i == visibleTools.Length - 1 && i % COLUMNS == 0;
			button.Halign = isCentered ? Gtk.Align.Center : Gtk.Align.Fill;

			grid.Attach (button, i % COLUMNS, i / COLUMNS, isCentered ? COLUMNS : 1, 1);
		}
	}
}
