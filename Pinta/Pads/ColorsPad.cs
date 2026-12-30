using Pinta.Core;
using Pinta.Docking;
using Pinta.Gui.Widgets;

namespace Pinta;

internal sealed class ColorsPad : IDockPad
{
	private readonly IPaletteService palette;
	private readonly ISettingsService settings;

	internal ColorsPad (IPaletteService palette, ISettingsService settings)
	{
		this.palette = palette;
		this.settings = settings;
	}

	public void Initialize (Dock workspace)
	{
		DockItem colorsItem = new (
			child: new ColorsPanel (palette, settings),
			uniqueName: "Colors",
			iconName: Resources.Icons.ColorPanel
		) {
			Label = Translations.GetString ("Colors"),
			KeepsNaturalHeight = true,
		};

		workspace.AddItem (colorsItem, DockPlacement.Right);
	}
}
