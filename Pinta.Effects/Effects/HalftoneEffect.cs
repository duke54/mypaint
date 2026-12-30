using System;
using System.Collections.Immutable;
using System.ComponentModel;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Imitates a print that consists of dots with different sizes.
/// </summary>
public sealed class HalftoneEffect : BaseEffect
{
	public override string Icon => Resources.Icons.EffectsStylizeHalftone;

	public sealed override bool IsTileable => false;

	public override string Name => Translations.GetString ("Halftone");

	public override bool IsConfigurable => true;

	public override string EffectMenuCategory => Translations.GetString ("Stylize");

	public HalftoneData Data => (HalftoneData) EffectData!; // NRT - Set in constructor

	private readonly IChromeService chrome;
	private readonly ISystemService system;
	private readonly IWorkspaceService workspace;
	public HalftoneEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		system = services.GetService<ISystemService> ();
		workspace = services.GetService<IWorkspaceService> ();
		EffectData = new HalftoneData ();
	}

	public override Task<bool> LaunchConfiguration ()
		=> chrome.LaunchSimpleEffectDialog (this, workspace);

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI roi)
	{
		HalftoneData data = Data;
		int threads = system.RenderThreads;
		ParallelOptions options = new () { MaxDegreeOfParallelism = threads };
		int width = source.Width;

		// Small details would destroy the shape of the dots.
		int radius = Math.Max (1, data.CellSize / 2);
		RectangleI area = source.GetSurroundingArea (roi, radius);
		int count = area.Width * area.Height;
		float[][] inks = new float[data.Monochrome ? 1 : 4][];
		for (int i = 0; i < inks.Length; i++)
			inks[i] = new float[count];

		double blackGeneration = data.BlackGeneration / 100d;

		Parallel.For (0, area.Height, options, y => {
			ReadOnlySpan<ColorBgra> row = source.GetReadOnlyPixelData ().Slice ((area.Top + y) * width + area.Left, area.Width);
			for (int x = 0; x < row.Length; x++) {

				ColorBgra color = row[x].ToStraightAlpha ();
				int index = y * area.Width + x;

				if (color.A == 0)
					continue;

				if (data.Monochrome) {
					inks[0][index] = (float) (1 - (0.114 * color.B + 0.587 * color.G + 0.299 * color.R) / 255);
					continue;
				}

				double cyan = 1 - color.R / 255d;
				double magenta = 1 - color.G / 255d;
				double yellow = 1 - color.B / 255d;
				double black = Math.Min (cyan, Math.Min (magenta, yellow)) * blackGeneration;
				double remaining = 1 - black;

				if (remaining > 0) {
					inks[0][index] = (float) ((cyan - black) / remaining);
					inks[1][index] = (float) ((magenta - black) / remaining);
					inks[2][index] = (float) ((yellow - black) / remaining);
				}
				inks[3][index] = (float) black;
			}
		});

		foreach (float[] ink in inks)
			BoxBlur.ApplySmooth (ink, area.Width, area.Height, radius, threads);

		// Different directions avoid visible interference between the inks.
		double[] angles = data.Monochrome ? [0] : [-30, 30, -45, 0];
		(double Sin, double Cos)[] directions = Array.ConvertAll (angles, angle => Math.SinCos ((data.Angle.Degrees + angle) * Math.PI / 180));

		float[] thresholds = GetThresholds (data.Pattern);
		ImmutableArray<PointD> samples = Sampling.CreateSamplingOffsets (data.Quality);

		// Without softness, the edges are as sharp as the quality allows.
		double softness = Math.Max (0.001, data.Softness / 100d);
		double cellSize = data.CellSize;

		Parallel.For (roi.Top, roi.Bottom + 1, options, y => {

			ReadOnlySpan<ColorBgra> sourceRow = source.GetReadOnlyPixelData ().Slice (y * width, width);
			Span<ColorBgra> destinationRow = destination.GetPixelData ().Slice (y * width, width);
			Span<double> values = stackalloc double[4];

			for (int x = roi.Left; x <= roi.Right; x++) {

				int index = (y - area.Top) * area.Width + x - area.Left;
				double red = 0, green = 0, blue = 0;

				foreach (PointD sample in samples) {

					double sampleX = x + sample.X;
					double sampleY = y + sample.Y;

					for (int i = 0; i < inks.Length; i++) {
						double value = inks[i][index];
						double u = (sampleX * directions[i].Cos - sampleY * directions[i].Sin) / cellSize;
						double v = (sampleX * directions[i].Sin + sampleY * directions[i].Cos) / cellSize;
						double threshold = thresholds[GetIndex (u - Math.Floor (u)) + LOOKUP_SIZE * GetIndex (v - Math.Floor (v))];
						values[i] = Math.Clamp ((value * (1 + softness) - threshold) / softness, 0, 1);
					}

					if (data.Monochrome) {
						red += 1 - values[0];
						green += 1 - values[0];
						blue += 1 - values[0];
					} else {
						red += (1 - values[0]) * (1 - values[3]);
						green += (1 - values[1]) * (1 - values[3]);
						blue += (1 - values[2]) * (1 - values[3]);
					}
				}

				double factor = (double) sourceRow[x].A / samples.Length;
				destinationRow[x] = ColorBgra.FromBgra (
					(byte) (blue * factor + 0.5),
					(byte) (green * factor + 0.5),
					(byte) (red * factor + 0.5),
					sourceRow[x].A);
			}
		});

		static int GetIndex (double position)
			=> Math.Min (LOOKUP_SIZE - 1, (int) (position * LOOKUP_SIZE));
	}

	private const int LOOKUP_SIZE = 128;

	/// <summary>
	/// Calculates the amount of ink from which the positions in a cell are covered. The covered part
	/// of the cell is always the same as the amount of ink.
	/// </summary>
	private static float[] GetThresholds (HalftonePattern pattern)
	{
		double[] distances = new double[LOOKUP_SIZE * LOOKUP_SIZE];
		int[] order = new int[distances.Length];

		for (int i = 0; i < distances.Length; i++) {
			double x = Math.Abs ((i % LOOKUP_SIZE + 0.5) / LOOKUP_SIZE - 0.5);
			double y = Math.Abs ((i / LOOKUP_SIZE + 0.5) / LOOKUP_SIZE - 0.5);
			order[i] = i;
			distances[i] = pattern switch {
				HalftonePattern.Dots => x * x + y * y,
				HalftonePattern.Diamond => x + y,
				HalftonePattern.Ellipse => x * x + 2.5 * y * y,
				HalftonePattern.Square => Math.Max (x, y),
				HalftonePattern.Lines => y,
				HalftonePattern.Crosshatch => Math.Min (x, y),
				_ => throw new InvalidEnumArgumentException (nameof (pattern), (int) pattern, typeof (HalftonePattern)),
			};
		}

		Array.Sort ((double[]) distances.Clone (), order);

		// Positions with the same distance have the same threshold.
		float[] result = new float[distances.Length];
		for (int start = 0; start < order.Length;) {
			int end = start;
			while (end < order.Length && distances[order[end]] - distances[order[start]] < 1e-9)
				end++;
			for (int i = start; i < end; i++)
				result[order[i]] = (start + end) / 2f / order.Length;
			start = end;
		}

		return result;
	}

	public sealed class HalftoneData : EffectData
	{
		[Caption ("Pattern")]
		public HalftonePattern Pattern { get; set; } = HalftonePattern.Dots;

		[Caption ("Monochrome")]
		public bool Monochrome { get; set; } = false;

		[Caption ("Cell Size")]
		[MinimumValue (2), MaximumValue (100)]
		public int CellSize { get; set; } = 8;

		[Caption ("Angle")]
		public DegreesAngle Angle { get; set; } = new (45);

		// Translators: The amount of black ink that replaces a mixture of cyan, magenta and yellow
		[Caption ("Black Generation")]
		[MinimumValue (0), MaximumValue (100)]
		public int BlackGeneration { get; set; } = 75;

		[Caption ("Softness")]
		[MinimumValue (0), MaximumValue (100)]
		public int Softness { get; set; } = 10;

		[Caption ("Quality")]
		[MinimumValue (1), MaximumValue (5)]
		public int Quality { get; set; } = 2;
	}

	public enum HalftonePattern
	{
		[Caption ("Dots")] Dots,
		[Caption ("Diamond")] Diamond,
		[Caption ("Ellipse")] Ellipse,
		[Caption ("Square")] Square,
		[Caption ("Lines")] Lines,
		[Caption ("Crosshatch")] Crosshatch,
	}
}
