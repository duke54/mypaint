using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Replaces the image by irregular pieces of glass with a border of lead.
/// </summary>
public sealed class StainedGlassEffect : BaseEffect
{
	public override string Icon => Resources.Icons.EffectsArtisticStainedGlass;

	public sealed override bool IsTileable => false;

	public override string Name => Translations.GetString ("Stained Glass");

	public override bool IsConfigurable => true;

	public override string EffectMenuCategory => Translations.GetString ("Artistic");

	public StainedGlassData Data => (StainedGlassData) EffectData!; // NRT - Set in constructor

	private readonly IChromeService chrome;
	private readonly ISystemService system;
	private readonly IWorkspaceService workspace;
	public StainedGlassEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		system = services.GetService<ISystemService> ();
		workspace = services.GetService<IWorkspaceService> ();
		EffectData = new StainedGlassData ();
	}

	public override Task<bool> LaunchConfiguration ()
		=> chrome.LaunchSimpleEffectDialog (this, workspace);

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI roi)
	{
		StainedGlassData data = Data;

		PolygonMosaic.Settings settings = new (
			GapWidth: data.CellSize * data.BorderWidth / 100d,
			GapColor: data.LeadColor.ToColorBgra (),
			BevelWidth: Math.Max (1, data.CellSize * 0.15),
			BevelDepth: data.BevelDepth / 100d,
			LightDirection: PolygonMosaic.GetLightDirection (data.LightAngle),
			UseAverageColor: data.CellColor == TileColorMode.Average);

		PolygonMosaic.Render (
			Tilings.CreateCells (new RectangleD (roi.X, roi.Y, roi.Width, roi.Height), data.CellSize, data.Seed.Value),
			data.CellSize,
			settings,
			source,
			destination,
			roi,
			system.RenderThreads);
	}

	public sealed class StainedGlassData : EffectData
	{
		[Caption ("Cell Size")]
		[MinimumValue (5), MaximumValue (250)]
		public int CellSize { get; set; } = 30;

		[Caption ("Cell Color")]
		public TileColorMode CellColor { get; set; } = TileColorMode.Average;

		[Caption ("Border Width")]
		[MinimumValue (0), MaximumValue (50)]
		public int BorderWidth { get; set; } = 10;

		[Caption ("Bevel Depth")]
		[MinimumValue (0), MaximumValue (100)]
		public int BevelDepth { get; set; } = 30;

		[Caption ("Light Angle")]
		public DegreesAngle LightAngle { get; set; } = new (135);

		// Translators: This is the metal lead, which holds the pieces of glass in a window.
		[Caption ("Lead Color")]
		public Color LeadColor { get; set; } = Color.Black;

		[Caption ("Random Pattern")]
		public RandomSeed Seed { get; set; } = new (0);
	}
}
