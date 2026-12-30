using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Replaces the image by dots.
/// </summary>
public sealed class PointillismEffect : BaseEffect
{
	public override string Icon => Resources.Icons.EffectsArtisticPointillism;

	public sealed override bool IsTileable => false;

	public override string Name => Translations.GetString ("Pointillism");

	public override bool IsConfigurable => true;

	public override string EffectMenuCategory => Translations.GetString ("Artistic");

	public PointillismData Data => (PointillismData) EffectData!; // NRT - Set in constructor

	private readonly IChromeService chrome;
	private readonly ISystemService system;
	private readonly IWorkspaceService workspace;
	public PointillismEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		system = services.GetService<ISystemService> ();
		workspace = services.GetService<IWorkspaceService> ();
		EffectData = new PointillismData ();
	}

	public override Task<bool> LaunchConfiguration ()
		=> chrome.LaunchSimpleEffectDialog (this, workspace);

	// The largest distance between a pixel and a dot that covers it, in cells
	private const int NEIGHBORS = 2;

	private readonly record struct Dot (double X, double Y, double Radius, float Order, ColorBgra Color);

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI roi)
	{
		PointillismData data = Data;
		ParallelOptions options = new () { MaxDegreeOfParallelism = system.RenderThreads };

		int size = data.CellSize;
		int columns = (roi.Width + size - 1) / size + 2 * NEIGHBORS;
		int rows = (roi.Height + size - 1) / size + 2 * NEIGHBORS;
		Dot[] dots = new Dot[columns * rows];

		Parallel.For (0, rows, options, row => {
			Random random = new (PolygonMosaic.HashCode (data.Seed.Value, row));
			for (int column = 0; column < columns; column++) {
				int left = roi.Left + (column - NEIGHBORS) * size;
				int top = roi.Top + (row - NEIGHBORS) * size;
				dots[row * columns + column] = CreateDot (source, data, left, top, random);
			}
		});

		ColorBgra background = data.BackgroundColor.ToColorBgra ();
		int width = source.Width;

		Parallel.For (roi.Top, roi.Bottom + 1, options, y => {

			ReadOnlySpan<ColorBgra> sourceRow = source.GetReadOnlyPixelData ().Slice (y * width, width);
			Span<ColorBgra> destinationRow = destination.GetPixelData ().Slice (y * width, width);
			Span<Dot> near = stackalloc Dot[(2 * NEIGHBORS + 1) * (2 * NEIGHBORS + 1)];
			int row = (y - roi.Top) / size;

			for (int x = roi.Left; x <= roi.Right; x++) {

				int column = (x - roi.Left) / size;
				int count = 0;

				for (int i = row; i <= row + 2 * NEIGHBORS; i++) {
					for (int j = column; j <= column + 2 * NEIGHBORS; j++) {

						Dot dot = dots[i * columns + j];
						double distanceX = x + 0.5 - dot.X;
						double distanceY = y + 0.5 - dot.Y;
						double limit = dot.Radius + 0.5;
						if (distanceX * distanceX + distanceY * distanceY >= limit * limit)
							continue;

						// Sort the dots by the order in which they are drawn.
						int position = count++;
						for (; position > 0 && near[position - 1].Order > dot.Order; position--)
							near[position] = near[position - 1];
						near[position] = dot;
					}
				}

				// The background has the shape of the image.
				ColorBgra color = Scale (background, sourceRow[x].A / 255d);

				for (int i = 0; i < count; i++) {
					Dot dot = near[i];
					double distance = Math.Sqrt ((x + 0.5 - dot.X) * (x + 0.5 - dot.X) + (y + 0.5 - dot.Y) * (y + 0.5 - dot.Y));
					double coverage = Math.Clamp (dot.Radius + 0.5 - distance, 0, 1);
					color = UserBlendOps.NormalBlendOp.ApplyStatic (color, Scale (dot.Color, coverage));
				}

				destinationRow[x] = color;
			}
		});
	}

	private static ColorBgra Scale (ColorBgra color, double factor)
		=> ColorBgra.FromBgraClamped (
			(float) (color.B * factor + 0.5),
			(float) (color.G * factor + 0.5),
			(float) (color.R * factor + 0.5),
			(float) (color.A * factor + 0.5));

	private static Dot CreateDot (ImageSurface source, PointillismData data, int left, int top, Random random)
	{
		int size = data.CellSize;
		double jitter = data.PlacementJitter / 100d;

		double x = left + size * (0.5 + jitter * (random.NextDouble () - 0.5));
		double y = top + size * (0.5 + jitter * (random.NextDouble () - 0.5));

		// All values are requested in any case, so that the pattern only depends on the seed.
		float order = random.NextSingle ();
		double hueChange = random.NextDouble () - 0.5;
		double valueChange = random.NextDouble () - 0.5;

		ColorBgra color = GetAverage (source, new RectangleI ((int) (x - size / 2d), (int) (y - size / 2d), size, size));

		if (color.A == 0)
			return new Dot (x, y, -1, order, color);

		// Dark areas have larger dots.
		double lightness = (0.114 * color.B + 0.587 * color.G + 0.299 * color.R) / color.A;
		double radius = size / 2d * data.CellFill / 100 * (1 - data.ToneResponse / 100d * 0.85 * lightness);

		if (data.ColorJitter > 0) {
			double strength = data.ColorJitter / 100d;
			HsvColor hsv = HsvColor.FromBgra (color);
			hsv = new HsvColor (
				(hsv.Hue + 120 * strength * hueChange + 360) % 360,
				hsv.Sat,
				Math.Clamp (hsv.Val + 0.5 * strength * valueChange, 0, 1));
			color = hsv.ToColor (color.A / 255d).ToColorBgra ();
		}

		return new Dot (x, y, radius, order, color);
	}

	private static ColorBgra GetAverage (ImageSurface source, RectangleI area)
	{
		RectangleI visible = area.Intersect (source.GetBounds ());

		if (visible.IsEmpty) {
			// Repeat the pixels at the edge of the image.
			return source.GetColorBgra (new PointI (
				Math.Clamp (area.X + area.Width / 2, 0, source.Width - 1),
				Math.Clamp (area.Y + area.Height / 2, 0, source.Height - 1)));
		}

		ReadOnlySpan<ColorBgra> pixels = source.GetReadOnlyPixelData ();
		int width = source.Width;
		long blue = 0, green = 0, red = 0, alpha = 0;

		for (int y = visible.Top; y <= visible.Bottom; y++) {
			foreach (ColorBgra pixel in pixels.Slice (y * width + visible.Left, visible.Width)) {
				blue += pixel.B;
				green += pixel.G;
				red += pixel.R;
				alpha += pixel.A;
			}
		}

		long count = (long) visible.Width * visible.Height;
		return ColorBgra.FromBgra (
			(byte) ((blue + count / 2) / count),
			(byte) ((green + count / 2) / count),
			(byte) ((red + count / 2) / count),
			(byte) ((alpha + count / 2) / count));
	}

	public sealed class PointillismData : EffectData
	{
		[Caption ("Cell Size")]
		[MinimumValue (3), MaximumValue (100)]
		public int CellSize { get; set; } = 10;

		[Caption ("Cell Fill")]
		[MinimumValue (10), MaximumValue (200)]
		public int CellFill { get; set; } = 120;

		[Caption ("Tone Response")]
		[MinimumValue (0), MaximumValue (100)]
		public int ToneResponse { get; set; } = 25;

		[Caption ("Placement Jitter")]
		[MinimumValue (0), MaximumValue (100)]
		public int PlacementJitter { get; set; } = 50;

		[Caption ("Color Jitter")]
		[MinimumValue (0), MaximumValue (100)]
		public int ColorJitter { get; set; } = 25;

		[Caption ("Background Color")]
		public Color BackgroundColor { get; set; } = Color.White;

		[Caption ("Random Pattern")]
		public RandomSeed Seed { get; set; } = new (0);
	}
}
