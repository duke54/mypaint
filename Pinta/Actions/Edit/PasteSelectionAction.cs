using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ClipperLib;
using Pinta.Core;

namespace Pinta.Actions;

/// <summary>
/// Pastes the outline of a selection that was copied with the Copy Selection command, and
/// combines it with the current selection. If the clipboard contains an image, a rectangle with
/// the size of the image is selected.
/// </summary>
internal sealed class PasteSelectionAction : IActionHandler
{
	private readonly EditActions edit;
	private readonly ChromeManager chrome;
	private readonly WorkspaceManager workspace;
	private readonly ToolManager tools;

	internal PasteSelectionAction (
		EditActions edit,
		ChromeManager chrome,
		WorkspaceManager workspace,
		ToolManager tools)
	{
		this.edit = edit;
		this.chrome = chrome;
		this.workspace = workspace;
		this.tools = tools;
	}

	void IActionHandler.Initialize ()
	{
		edit.PasteSelection.Activated += ReplaceActivated;
		edit.PasteSelectionUnion.Activated += UnionActivated;
		edit.PasteSelectionExclude.Activated += ExcludeActivated;
		edit.PasteSelectionIntersect.Activated += IntersectActivated;
		edit.PasteSelectionXor.Activated += XorActivated;
	}

	void IActionHandler.Uninitialize ()
	{
		edit.PasteSelection.Activated -= ReplaceActivated;
		edit.PasteSelectionUnion.Activated -= UnionActivated;
		edit.PasteSelectionExclude.Activated -= ExcludeActivated;
		edit.PasteSelectionIntersect.Activated -= IntersectActivated;
		edit.PasteSelectionXor.Activated -= XorActivated;
	}

	private void ReplaceActivated (object sender, EventArgs e)
		=> Paste (CombineMode.Replace, Translations.GetString ("Paste Selection"));

	private void UnionActivated (object sender, EventArgs e)
		=> Paste (CombineMode.Union, Translations.GetString ("Paste Selection: Add"));

	private void ExcludeActivated (object sender, EventArgs e)
		=> Paste (CombineMode.Exclude, Translations.GetString ("Paste Selection: Exclude"));

	private void IntersectActivated (object sender, EventArgs e)
		=> Paste (CombineMode.Intersect, Translations.GetString ("Paste Selection: Intersect"));

	private void XorActivated (object sender, EventArgs e)
		=> Paste (CombineMode.Xor, Translations.GetString ("Paste Selection: Invert"));

	private async void Paste (CombineMode mode, string historyText)
	{
		Document document = workspace.ActiveDocument;

		tools.Commit ();

		List<List<IntPoint>>? polygons = await ReadPolygons ();

		if (polygons is null) {
			await chrome.ShowMessageDialog (
				chrome.MainWindow,
				Translations.GetString ("Selection cannot be pasted"),
				Translations.GetString ("The clipboard contains neither a selection nor an image."));
			return;
		}

		// The document could have been closed while the clipboard was read.
		if (!workspace.HasOpenDocuments || workspace.ActiveDocument != document)
			return;

		SelectionHistoryItem historyItem = new (workspace, Resources.StandardIcons.EditPaste, historyText);
		historyItem.TakeSnapshot ();

		document.CombineSelection (mode, polygons);

		document.History.PushNewItem (historyItem);
		document.Workspace.Invalidate ();
	}

	private static async Task<List<List<IntPoint>>?> ReadPolygons ()
	{
		Gdk.Clipboard clipboard = GdkExtensions.GetDefaultClipboard ();

		try {
			if (SelectionTextFormat.Parse (await clipboard.ReadTextAsync ()) is List<List<IntPoint>> polygons)
				return polygons;
		} catch (GLib.GException) {
			// The clipboard doesn't contain text.
		}

		Gdk.Texture? texture = await clipboard.ReadTextureAsync ();

		if (texture is null)
			return null;

		return [[
			new (0, 0),
			new (texture.Width, 0),
			new (texture.Width, texture.Height),
			new (0, texture.Height),
			new (0, 0),
		]];
	}
}
