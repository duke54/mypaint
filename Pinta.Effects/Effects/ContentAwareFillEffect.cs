using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Removes the content of the selected area, and fills it with similar parts of its surroundings.
/// </summary>
public sealed class ContentAwareFillEffect (IServiceProvider services) : SelectionEffect<ContentAwareFillEffect.ContentAwareFillData> (services)
{
	public override string Icon => Resources.Icons.EffectsSelectionContentAwareFill;

	public override string Name => Translations.GetString ("Content-Aware Fill");

	public override async Task<bool> Prepare (bool configure)
	{
		if (Workspace.ActiveDocument.Selection.Visible)
			return await base.Prepare (configure);

		await Chrome.ShowMessageDialog (
			Chrome.MainWindow,
			Translations.GetString ("An area must be selected"),
			Translations.GetString ("Select the object that should be removed, with a small distance to its edge."));

		return false;
	}

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		if (Mask is null)
			source.CopyArea (destination, area);
		else
			PatchFill.Render (source, Mask, destination, area, Data.SearchDistance, Data.Seed.Value, Threads);
	}

	public sealed class ContentAwareFillData : EffectData
	{
		[Caption ("Search Distance")]
		[Hint ("Parts of the image up to this distance are used for the filling.")]
		[MinimumValue (10), MaximumValue (500)]
		public int SearchDistance { get; set; } = 100;

		[Caption ("Variant")]
		public RandomSeed Seed { get; set; } = new (0);
	}
}
