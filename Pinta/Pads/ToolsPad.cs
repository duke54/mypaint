using System;
using Pinta.Core;
using Pinta.Docking;
using Pinta.Gui.Widgets;

namespace Pinta;

internal static class ToolsPad
{
	public static FloatingWindow Create (ToolManager tools, Func<Size, WindowPlacement> defaultPlacement)
		=> new (
			"tools",
			Translations.GetString ("Tools"),
			new ToolBoxWidget (tools),
			isResizable: false,
			defaultPlacement);
}
