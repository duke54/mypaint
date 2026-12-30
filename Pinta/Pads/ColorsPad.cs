using System;
using Pinta.Core;
using Pinta.Docking;
using Pinta.Gui.Widgets;

namespace Pinta;

internal static class ColorsPad
{
	public static FloatingWindow Create (ColorsPanel panel, Func<Size, WindowPlacement> defaultPlacement)
		=> new (
			"colors",
			Translations.GetString ("Colors"),
			panel,
			isResizable: false,
			defaultPlacement);
}
