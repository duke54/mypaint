using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Draws clouds with many colors.
/// </summary>
public sealed class TurbulenceEffect : BaseEffect
{
	public override string Icon => Resources.Icons.EffectsRenderTurbulence;

	public sealed override bool IsTileable => false;

	public override string Name => Translations.GetString ("Turbulence");

	public override bool IsConfigurable => true;

	public override string EffectMenuCategory => Translations.GetString ("Render");

	public TurbulenceData Data => (TurbulenceData) EffectData!; // NRT - Set in constructor

	private readonly IChromeService chrome;
	private readonly ISystemService system;
	private readonly IWorkspaceService workspace;
	public TurbulenceEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		system = services.GetService<ISystemService> ();
		workspace = services.GetService<IWorkspaceService> ();
		EffectData = new TurbulenceData ();
	}

	public override Task<bool> LaunchConfiguration ()
		=> chrome.LaunchSimpleEffectDialog (this, workspace);

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI roi)
	{
		TurbulenceData data = Data;
		ParallelOptions options = new () { MaxDegreeOfParallelism = system.RenderThreads };
		using ImageSurface pattern = CairoExtensions.CreateImageSurface (Format.Argb32, roi.Width, roi.Height);

		Parallel.For (0, roi.Height, options, y => {
			Span<ColorBgra> row = pattern.GetPixelData ().Slice (y * roi.Width, roi.Width);
			for (int x = 0; x < row.Length; x++)
				row[x] = GetColor (data, roi.X + x, roi.Y + y);
		});

		pattern.MarkDirty ();

		using Context context = new (destination);
		context.Rectangle (roi.ToDouble ());
		context.Clip ();
		context.SetSourceSurface (source, 0, 0);
		context.Operator = Operator.Source;
		context.Paint ();

		if (data.BlendModes[data.BlendMode] is BlendMode mode) {
			context.BlendSurface (pattern, new PointD (roi.X, roi.Y), mode);
		} else {
			context.SetSourceSurface (pattern, roi.X, roi.Y);
			context.Paint ();
		}
	}

	private static ColorBgra GetColor (TurbulenceData data, int x, int y)
	{
		bool isTurbulence = data.Noise == TurbulenceNoise.Turbulence;
		double persistence = data.Roughness / 100d;

		return ColorBgra.FromBgr (GetValue (0), GetValue (1), GetValue (2));

		// The channels have different patterns.
		byte GetValue (int channel)
		{
			double frequency = 1d / data.Period;
			double amplitude = 1;
			double sum = 0;
			double total = 0;

			for (int octave = 0; octave < data.Octaves; octave++) {
				double noise = GetNoise (x * frequency, y * frequency, data.Seed.Value + 7 * octave + 61 * channel);
				sum += amplitude * (isTurbulence ? Math.Abs (noise) : noise);
				total += amplitude;
				frequency *= 2;
				amplitude *= persistence;
			}

			// The noise seldom reaches its limits.
			double value = 1.6 * sum / total;
			return Utility.ClampToByte (255 * (isTurbulence ? value : (1 + value) / 2));
		}
	}

	private static double GetNoise (double x, double y, int seed)
	{
		// The pattern of the noise is symmetric around the origin, which is moved outside of the image.
		x += 64.3 + seed % 13;
		y += 64.7 + seed % 17;
		double floorX = Math.Floor (x);
		double floorY = Math.Floor (y);
		return PerlinNoise.Compute (
			unchecked((byte) (int) floorX),
			unchecked((byte) (int) floorY),
			new PointD (x - floorX, y - floorY),
			unchecked((byte) seed));
	}

	public sealed class TurbulenceData : EffectData
	{
		[Caption ("Octaves")]
		[MinimumValue (1), MaximumValue (10)]
		public int Octaves { get; set; } = 6;

		// Translators: The size of the largest structures in the pattern
		[Caption ("Period")]
		[MinimumValue (2), MaximumValue (1000)]
		public int Period { get; set; } = 150;

		[Caption ("Roughness")]
		[MinimumValue (0), MaximumValue (100)]
		public int Roughness { get; set; } = 50;

		[Caption ("Noise")]
		public TurbulenceNoise Noise { get; set; } = TurbulenceNoise.Turbulence;

		[Caption ("Random Noise Seed")]
		public RandomSeed Seed { get; set; } = new (0);

		[Caption ("Blend Mode")]
		[StaticList (nameof (BlendModes))]
		public string BlendMode { get; set; } = ToolBlending.GetLabel (null);

		[Skip]
		public Dictionary<string, object> BlendModes { get; set; } =
			ToolBlending.Modes.ToDictionary (ToolBlending.GetLabel, mode => (object) mode!);
	}

	public enum TurbulenceNoise
	{
		// Translators: A pattern with sharp dark lines
		[Caption ("Turbulence")] Turbulence,

		// Translators: A pattern that is similar to clouds
		[Caption ("Fractal sum")] FractalSum,
	}
}
