using System;
using System.Threading.Tasks;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// An effect whose settings are shown in the standard dialog.
/// </summary>
public abstract class OptionsEffect<TData> : BaseEffect where TData : EffectData, new()
{
	private readonly ISystemService system;

	protected OptionsEffect (IServiceProvider services)
	{
		Chrome = services.GetService<IChromeService> ();
		Workspace = services.GetService<IWorkspaceService> ();
		system = services.GetService<ISystemService> ();
		EffectData = new TData ();
	}

	public override bool IsTileable => true;

	public override bool IsConfigurable => true;

	public TData Data => (TData) EffectData!; // NRT - Set in constructor

	protected IChromeService Chrome { get; }
	protected IWorkspaceService Workspace { get; }
	protected int Threads => system.RenderThreads;

	public override Task<bool> LaunchConfiguration ()
		=> Chrome.LaunchSimpleEffectDialog (this, Workspace);
}
