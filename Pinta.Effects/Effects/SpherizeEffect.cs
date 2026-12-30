using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Shows the image on the surface of a sphere.
/// </summary>
public sealed class SpherizeEffect : BaseEffect
{
	public override string Icon => Resources.Icons.EffectsDistortSpherize;

	public sealed override bool IsTileable => true;

	public override string Name => Translations.GetString ("Spherize");

	public override bool IsConfigurable => true;

	public override string EffectMenuCategory => Translations.GetString ("Distort");

	public SpherizeData Data => (SpherizeData) EffectData!; // NRT - Set in constructor

	private readonly IChromeService chrome;
	private readonly ILivePreview live_preview;
	private readonly IPaletteService palette;
	private readonly IWorkspaceService workspace;
	public SpherizeEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		live_preview = services.GetService<ILivePreview> ();
		palette = services.GetService<IPaletteService> ();
		workspace = services.GetService<IWorkspaceService> ();
		EffectData = new SpherizeData ();
	}

	public override Task<bool> LaunchConfiguration ()
		=> chrome.LaunchSimpleEffectDialog (this, workspace);

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI roi)
	{
		SpherizeData data = Data;
		Warp.Settings settings = Warp.CreateSettings (data, live_preview.RenderBounds, palette);

		Span<ColorBgra> destinationData = destination.GetPixelData ();
		ReadOnlySpan<ColorBgra> sourceData = source.GetReadOnlyPixelData ();

		double radius = settings.defaultRadius * data.Radius / 100;
		double amount = data.Amount / 100d;

		foreach (var pixel in Tiling.GeneratePixelOffsets (roi, source.GetSize ()))
			destinationData[pixel.memoryOffset] = Warp.GetPixelColor (
				settings,
				InverseTransform,
				source,
				sourceData[pixel.memoryOffset],
				pixel);

		PointD InverseTransform (Warp.Settings settings, PointD position)
		{
			double distance = position.Magnitude () / radius;

			if (distance >= 1 || distance == 0)
				return position;

			// A sphere shows the center larger than the border. Negative values show the opposite.
			double target = amount >= 0
				? Math.Asin (distance) * 2 / Math.PI
				: Math.Sin (distance * Math.PI / 2);

			double factor = Mathematics.Lerp (distance, target, Math.Abs (amount)) / distance;
			return position.Scaled (factor);
		}
	}

	public sealed class SpherizeData : EffectData, Warp.IEffectData
	{
		[Caption ("Amount")]
		[MinimumValue (-100), MaximumValue (100)]
		public int Amount { get; set; } = 100;

		[Caption ("Radius")]
		[MinimumValue (1), MaximumValue (200)]
		public int Radius { get; set; } = 100;

		[Caption ("Center")]
		public CenterOffset<double> CenterOffset { get; set; }

		[Caption ("Edge Behavior")]
		public EdgeBehavior EdgeBehavior { get; set; } = EdgeBehavior.Clamp;

		[Caption ("Quality")]
		[MinimumValue (1), MaximumValue (5)]
		public int Quality { get; set; } = 2;

		[Skip]
		public override bool IsDefault => Amount == 0;
	}
}
