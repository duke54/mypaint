using Pinta.Core;

namespace Pinta.Gui.Widgets;

internal static class ColorPanelFocus
{
	/// <summary>
	/// After a text field was used, tools should be able to handle the keyboard again.
	/// </summary>
	public static void ReturnToCanvas ()
	{
		if (PintaCore.Workspace.HasOpenDocuments)
			PintaCore.Workspace.ActiveWorkspace.GrabFocusToCanvas ();
	}
}
