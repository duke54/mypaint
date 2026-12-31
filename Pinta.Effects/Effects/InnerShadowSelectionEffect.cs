using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Draws a shadow at the edge of the selected area, as if it was lower than its surroundings.
/// </summary>
public sealed class InnerShadowSelectionEffect : InnerShadowEffect
{
	private readonly IWorkspaceService workspace;

	public InnerShadowSelectionEffect (IServiceProvider services) : base (services)
	{
		workspace = services.GetService<IWorkspaceService> ();
		Data.CanvasEdge = true;
	}

	public override string Icon => Resources.Icons.EffectsSelectionInnerShadow;

	public override string Name => Translations.GetString ("Inner Shadow");

	public override string EffectMenuCategory => Translations.GetString ("Selection");

	/// <summary>
	/// The selected pixels are opaque. This can be set by tests.
	/// </summary>
	internal ImageSurface? Mask { get; set; }

	public override Task<bool> Prepare (bool configure)
	{
		Mask = SelectionMask.Create (workspace.ActiveDocument);
		return Task.FromResult (true);
	}

	public override void Release () => Mask = null;

	private protected override ImageSurface GetShapeImage (ImageSurface source) => Mask ?? source;
}
