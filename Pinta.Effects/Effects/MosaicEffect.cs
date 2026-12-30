using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Replaces the image by tiles with the colors of the image.
/// </summary>
public sealed class MosaicEffect : BaseEffect
{
	public override string Icon => Resources.Icons.EffectsArtisticMosaic;

	public sealed override bool IsTileable => false;

	public override string Name => Translations.GetString ("Mosaic");

	public override bool IsConfigurable => true;

	public override string EffectMenuCategory => Translations.GetString ("Artistic");

	public MosaicData Data => (MosaicData) EffectData!; // NRT - Set in constructor

	private readonly IChromeService chrome;
	private readonly ISystemService system;
	private readonly IWorkspaceService workspace;
	public MosaicEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		system = services.GetService<ISystemService> ();
		workspace = services.GetService<IWorkspaceService> ();
		EffectData = new MosaicData ();
	}

	public override Task<bool> LaunchConfiguration ()
		=> chrome.LaunchSimpleEffectDialog (this, workspace);

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI roi)
	{
		MosaicData data = Data;

		PointD anchor = new (
			roi.X + roi.Width * (1 + data.Anchor.Horizontal) / 2,
			roi.Y + roi.Height * (1 + data.Anchor.Vertical) / 2);

		RectangleD area = new (roi.X, roi.Y, roi.Width, roi.Height);

		PolygonMosaic.Settings settings = new (
			GapWidth: data.GroutWidth,
			GapColor: data.GroutColor.ToColorBgra (),
			BevelWidth: Math.Max (1, data.TileSize * 0.15),
			BevelDepth: data.BevelDepth / 100d,
			LightDirection: PolygonMosaic.GetLightDirection (data.LightAngle),
			UseAverageColor: data.TileColor == TileColorMode.Average,
			PositionJitter: data.TileSize * data.PositionJitter / 100d,
			LightnessJitter: data.LightnessJitter / 100d * 0.5,
			Seed: data.Seed.Value);

		PolygonMosaic.Render (
			Tilings.Create (data.TileShape, area, data.TileSize, anchor, data.Seed.Value),
			data.TileSize,
			settings,
			source,
			destination,
			roi,
			system.RenderThreads);
	}

	public sealed class MosaicData : EffectData
	{
		[Caption ("Tile Shape")]
		public MosaicTileShape TileShape { get; set; } = MosaicTileShape.Square;

		[Caption ("Tile Size")]
		[MinimumValue (5), MaximumValue (250)]
		public int TileSize { get; set; } = 25;

		[Caption ("Bevel Depth")]
		[MinimumValue (0), MaximumValue (100)]
		public int BevelDepth { get; set; } = 30;

		// Translators: Grout is the material between tiles.
		[Caption ("Grout Width")]
		[MinimumValue (0), MaximumValue (20), IncrementValue (0.5), DigitsValue (1)]
		public double GroutWidth { get; set; } = 2;

		// Translators: Grout is the material between tiles.
		[Caption ("Grout Color")]
		public Color GroutColor { get; set; } = new (0.2, 0.2, 0.2);

		[Caption ("Tile Color")]
		public TileColorMode TileColor { get; set; } = TileColorMode.Average;

		[Caption ("Light Angle")]
		public DegreesAngle LightAngle { get; set; } = new (135);

		[Caption ("Lightness Jitter")]
		[MinimumValue (0), MaximumValue (100)]
		public int LightnessJitter { get; set; } = 0;

		[Caption ("Position Jitter")]
		[MinimumValue (0), MaximumValue (100)]
		public int PositionJitter { get; set; } = 0;

		[Caption ("Anchor")]
		public CenterOffset<double> Anchor { get; set; } = new (0, 0);

		[Caption ("Random Pattern")]
		public RandomSeed Seed { get; set; } = new (0);
	}
}
