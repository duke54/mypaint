using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

public sealed class ExposureEffect : BaseEffect
{
	public override string Icon => Resources.Icons.AdjustmentsBrightnessContrast;

	public sealed override bool IsTileable => true;

	public override string Name => Translations.GetString ("Exposure");

	public override bool IsConfigurable => true;

	public ExposureData Data => (ExposureData) EffectData!; // NRT - Set in constructor

	private readonly IChromeService chrome;
	private readonly IWorkspaceService workspace;
	public ExposureEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		workspace = services.GetService<IWorkspaceService> ();
		EffectData = new ExposureData ();
	}

	public override Task<bool> LaunchConfiguration ()
		=> chrome.LaunchSimpleEffectDialog (this, workspace);

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI roi)
	{
		// One step doubles the amount of light, as for a camera.
		double gain = Math.Pow (2, Data.Exposure);
		ColorTables.FromGains (gain, gain, gain).Apply (source, destination, roi);
	}

	public sealed class ExposureData : EffectData
	{
		[Caption ("Exposure")]
		[MinimumValue (-5), MaximumValue (5)]
		public double Exposure { get; set; } = 0;

		[Skip]
		public override bool IsDefault => Exposure == 0;
	}
}
