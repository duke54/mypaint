using System;
using Pinta.Core;

namespace Pinta.Actions;

/// <summary>
/// Copies the outline of the selection, rather than the pixels in it.
/// </summary>
internal sealed class CopySelectionAction : IActionHandler
{
	private readonly EditActions edit;
	private readonly WorkspaceManager workspace;
	private readonly ToolManager tools;

	internal CopySelectionAction (
		EditActions edit,
		WorkspaceManager workspace,
		ToolManager tools)
	{
		this.edit = edit;
		this.workspace = workspace;
		this.tools = tools;
	}

	void IActionHandler.Initialize ()
	{
		edit.CopySelection.Activated += Activated;
	}

	void IActionHandler.Uninitialize ()
	{
		edit.CopySelection.Activated -= Activated;
	}

	private void Activated (object sender, EventArgs e)
	{
		tools.Commit ();

		DocumentSelection selection = workspace.ActiveDocument.Selection;

		if (!selection.Visible)
			return;

		GdkExtensions.GetDefaultClipboard ().SetText (SelectionTextFormat.Serialize (selection.SelectionPolygons));
	}
}
