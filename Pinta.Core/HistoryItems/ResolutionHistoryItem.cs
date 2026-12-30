namespace Pinta.Core;

public sealed class ResolutionHistoryItem : BaseHistoryItem
{
	private readonly Document document;
	private ImageResolution other_resolution;

	public ResolutionHistoryItem (Document document, ImageResolution oldResolution)
		: base (Resources.Icons.ImageResize, Translations.GetString ("Change Resolution"))
	{
		this.document = document;
		other_resolution = oldResolution;
	}

	public override void Undo () => Swap ();

	public override void Redo () => Swap ();

	private void Swap ()
		=> (document.Resolution, other_resolution) = (other_resolution, document.Resolution);
}
