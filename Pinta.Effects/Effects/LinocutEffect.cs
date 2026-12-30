using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Imitates a print of a block into which lines were cut.
/// </summary>
public sealed class LinocutEffect : BaseEffect
{
	public override string Icon => Resources.Icons.EffectsArtisticLinocut;

	public sealed override bool IsTileable => false;

	public override string Name => Translations.GetString ("Linocut");

	public override bool IsConfigurable => true;

	public override string EffectMenuCategory => Translations.GetString ("Artistic");

	public LinocutData Data => (LinocutData) EffectData!; // NRT - Set in constructor

	private readonly IChromeService chrome;
	private readonly ISystemService system;
	private readonly IWorkspaceService workspace;
	public LinocutEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		system = services.GetService<ISystemService> ();
		workspace = services.GetService<IWorkspaceService> ();
		EffectData = new LinocutData ();
	}

	public override Task<bool> LaunchConfiguration ()
		=> chrome.LaunchSimpleEffectDialog (this, workspace);

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI roi)
	{
		LinocutData data = Data;
		int threads = system.RenderThreads;
		ParallelOptions options = new () { MaxDegreeOfParallelism = threads };
		int width = source.Width;

		// Smooth areas are necessary for clean lines.
		int radius = data.LineSpacing;
		RectangleI area = source.GetSurroundingArea (roi, radius);
		float[] darkness = new float[area.Width * area.Height];
		double contrast = data.Contrast >= 0 ? 1 + data.Contrast / 25d : 1 + data.Contrast / 100d;
		double exponent = Math.Max (0.05, data.Gamma);

		Parallel.For (0, area.Height, options, y => {
			ReadOnlySpan<ColorBgra> row = source.GetReadOnlyPixelData ().Slice ((area.Top + y) * width + area.Left, area.Width);
			for (int x = 0; x < row.Length; x++) {
				ColorBgra color = row[x];
				// Transparent parts look like white paper.
				double lightness = (0.114 * color.B + 0.587 * color.G + 0.299 * color.R + 255 - color.A) / 255;
				lightness = Math.Clamp (0.5 + (lightness - 0.5) * contrast, 0, 1);
				darkness[y * area.Width + x] = (float) (1 - Math.Pow (lightness, 1 / exponent));
			}
		});

		float[] smoothDarkness = (float[]) darkness.Clone ();
		BoxBlur.ApplySmooth (smoothDarkness, area.Width, area.Height, radius, threads);

		double angle = data.Angle.ToRadians ().Radians;
		(double sin, double cos) = Math.SinCos (angle);
		double spacing = data.LineSpacing;
		double roughness = data.Roughness / 100d;
		byte seed = unchecked((byte) data.Seed.Value);
		ColorBgra ink = data.InkColor.ToColorBgra ();
		ColorBgra paper = data.PaperColor.ToColorBgra ();

		Parallel.For (roi.Top, roi.Bottom + 1, options, y => {

			ReadOnlySpan<ColorBgra> sourceRow = source.GetReadOnlyPixelData ().Slice (y * width, width);
			Span<ColorBgra> destinationRow = destination.GetPixelData ().Slice (y * width, width);

			for (int x = roi.Left; x <= roi.Right; x++) {

				int index = (y - area.Top) * area.Width + x - area.Left;

				// The exact value keeps the edges sharp, and the smooth value avoids noise.
				double value = 0.35 * darkness[index] + 0.65 * smoothDarkness[index];

				double along = x * cos - y * sin;
				double across = x * sin + y * cos;
				double coverage;

				switch (data.LineMode) {
					case LinocutLineMode.CrossHatch:
						// The second direction only appears in dark areas. Both directions together cover as much as one would.
						double second = 0.8 * Math.Max (0, value - 0.3) / 0.7;
						double first = 1 - (1 - value) / (1 - second);
						coverage = Math.Max (GetLine (across, along, first, 0), GetLine (along, across, second, 1));
						break;
					case LinocutLineMode.Contour:
						// The lines follow the shapes in the image, like the lines on a map.
						coverage = GetLine (across + 4 * spacing * smoothDarkness[index], along, value, 0);
						break;
					default:
						coverage = GetLine (across, along, value, 0);
						break;
				}

				ColorBgra color = ColorBgra.Lerp (paper, ink, coverage);
				double opacity = sourceRow[x].A / 255d;
				destinationRow[x] = ColorBgra.FromBgraClamped (
					(float) (color.B * opacity + 0.5),
					(float) (color.G * opacity + 0.5),
					(float) (color.R * opacity + 0.5),
					(float) (color.A * opacity + 0.5));
			}
		});

		// Returns the part of a pixel that is covered by a line. Dark areas have wide lines.
		double GetLine (double across, double along, double value, int direction)
		{
			if (value <= 0.02)
				return 0;

			if (roughness > 0) {
				// The lines are neither straight nor equally wide.
				double bend = GetNoise (across / (3 * spacing), along / (12 * spacing), direction);
				double edge = GetNoise (across / spacing * 1.7, along / (1.5 * spacing), direction + 2);
				double detail = GetNoise (across / 2.5, along / 5, direction + 4);
				across += roughness * spacing * 0.6 * bend;
				value += roughness * (0.35 * edge + 0.15 * detail) * Math.Min (1, 4 * value * (1.05 - value));
			}

			double position = across / spacing;
			double distance = Math.Abs (position - Math.Floor (position) - 0.5) * spacing; // From the middle of the line
			double halfWidth = value >= 0.98 ? spacing : value * spacing / 2;
			return Math.Clamp (halfWidth - distance + 0.5, 0, 1);
		}

		double GetNoise (double u, double v, int layer)
		{
			double floorU = Math.Floor (u);
			double floorV = Math.Floor (v);
			return PerlinNoise.Compute (
				unchecked((byte) (int) floorU),
				unchecked((byte) (int) floorV),
				new PointD (u - floorU, v - floorV),
				unchecked((byte) (seed + 37 * layer)));
		}
	}

	public sealed class LinocutData : EffectData
	{
		[Caption ("Line Mode")]
		public LinocutLineMode LineMode { get; set; } = LinocutLineMode.Parallel;

		[Caption ("Angle")]
		public DegreesAngle Angle { get; set; } = new (45);

		[Caption ("Line Spacing")]
		[MinimumValue (3), MaximumValue (50)]
		public int LineSpacing { get; set; } = 8;

		[Caption ("Contrast")]
		[MinimumValue (-100), MaximumValue (100)]
		public int Contrast { get; set; } = 20;

		[Caption ("Gamma")]
		[MinimumValue (0), MaximumValue (5), IncrementValue (0.1), DigitsValue (2)]
		public double Gamma { get; set; } = 1;

		[Caption ("Roughness")]
		[MinimumValue (0), MaximumValue (100)]
		public int Roughness { get; set; } = 30;

		[Caption ("Random Pattern")]
		public RandomSeed Seed { get; set; } = new (0);

		[Caption ("Ink Color")]
		public Color InkColor { get; set; } = Color.Black;

		[Caption ("Paper Color")]
		public Color PaperColor { get; set; } = Color.White;
	}

	public enum LinocutLineMode
	{
		[Caption ("Parallel")] Parallel,
		[Caption ("Contour")] Contour,
		[Caption ("Cross-hatch")] CrossHatch,
	}
}
