namespace Pinta.Core;

/// <summary>
/// Records that a layer was moved to another position in the layer collection.
/// </summary>
public sealed class MoveLayerHistoryItem : BaseHistoryItem
{
	private readonly int old_index;
	private readonly int new_index;

	public MoveLayerHistoryItem (string icon, string text, int oldIndex, int newIndex) : base (icon, text)
	{
		old_index = oldIndex;
		new_index = newIndex;
	}

	public override void Undo ()
		=> PintaCore.Workspace.ActiveDocument.Layers.MoveLayer (new_index, old_index);

	public override void Redo ()
		=> PintaCore.Workspace.ActiveDocument.Layers.MoveLayer (old_index, new_index);
}
