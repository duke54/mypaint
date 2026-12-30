using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

public sealed class TemperatureTintEffect : BaseEffect
{
	public override string Icon => Resources.Icons.AdjustmentsHueSaturation;

	public sealed override bool IsTileable => true;

	public override string Name => Translations.GetString ("Temperature / Tint");

	public override bool IsConfigurable => true;

	public TemperatureTintData Data => (TemperatureTintData) EffectData!; // NRT - Set in constructor

	private readonly IChromeService chrome;
	private readonly IWorkspaceService workspace;
	public TemperatureTintEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		workspace = services.GetService<IWorkspaceService> ();
		EffectData = new TemperatureTintData ();
	}

	public override Task<bool> LaunchConfiguration ()
		=> chrome.LaunchSimpleEffectDialog (this, workspace);

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI roi)
	{
		// Positive temperatures are warmer (more red, less blue).
		// Positive tints are more magenta, and negative tints are more green.
		double temperature = Data.Temperature / 100d;
		double tint = Data.Tint / 100d;

		double red = Math.Pow (2, 0.6 * temperature + 0.2 * tint);
		double green = Math.Pow (2, -0.4 * tint);
		double blue = Math.Pow (2, -0.8 * temperature + 0.2 * tint);

		// Keep the brightness of gray areas.
		double brightness = 0.2126 * red + 0.7152 * green + 0.0722 * blue;

		ColorTables
			.FromGains (blue / brightness, green / brightness, red / brightness)
			.Apply (source, destination, roi);
	}

	public sealed class TemperatureTintData : EffectData
	{
		[Caption ("Temperature")]
		[MinimumValue (-100), MaximumValue (100)]
		public int Temperature { get; set; } = 0;

		[Caption ("Tint")]
		[MinimumValue (-100), MaximumValue (100)]
		public int Tint { get; set; } = 0;

		[Skip]
		public override bool IsDefault => Temperature == 0 && Tint == 0;
	}
}
