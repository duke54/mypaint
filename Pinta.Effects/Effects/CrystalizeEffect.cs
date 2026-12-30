using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Divides the image into irregular cells with a single color.
/// </summary>
public sealed class CrystalizeEffect : BaseEffect
{
	public override string Icon => Resources.Icons.EffectsDistortCrystalize;

	public sealed override bool IsTileable => false;

	public override string Name => Translations.GetString ("Crystalize");

	public override bool IsConfigurable => true;

	public override string EffectMenuCategory => Translations.GetString ("Distort");

	public CrystalizeData Data => (CrystalizeData) EffectData!; // NRT - Set in constructor

	private readonly IChromeService chrome;
	private readonly ISystemService system;
	private readonly IWorkspaceService workspace;
	public CrystalizeEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		system = services.GetService<ISystemService> ();
		workspace = services.GetService<IWorkspaceService> ();
		EffectData = new CrystalizeData ();
	}

	public override Task<bool> LaunchConfiguration ()
		=> chrome.LaunchSimpleEffectDialog (this, workspace);

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI roi)
	{
		// The color comes from a random position in the cell.
		PolygonMosaic.Settings settings = new (
			GapWidth: 0,
			GapColor: ColorBgra.Zero,
			PositionJitter: Data.CellSize / 4d,
			Seed: Data.Seed.Value);

		PolygonMosaic.Render (
			Tilings.CreateCells (new RectangleD (roi.X, roi.Y, roi.Width, roi.Height), Data.CellSize, Data.Seed.Value),
			Data.CellSize,
			settings,
			source,
			destination,
			roi,
			system.RenderThreads);
	}

	public sealed class CrystalizeData : EffectData
	{
		[Caption ("Cell Size")]
		[MinimumValue (3), MaximumValue (250)]
		public int CellSize { get; set; } = 8;

		[Caption ("Random Pattern")]
		public RandomSeed Seed { get; set; } = new (0);
	}
}
