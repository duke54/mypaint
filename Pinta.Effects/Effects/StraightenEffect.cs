using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Rotates the image by a small angle and enlarges it, so that no corners are empty.
/// </summary>
public sealed class StraightenEffect : BaseEffect
{
	public override string Icon => Resources.Icons.EffectsPhotoStraighten;

	public sealed override bool IsTileable => true;

	public override string Name => Translations.GetString ("Straighten");

	public override bool IsConfigurable => true;

	public override string EffectMenuCategory => Translations.GetString ("Photo");

	public StraightenData Data => (StraightenData) EffectData!; // NRT - Set in constructor

	private readonly IChromeService chrome;
	private readonly ILivePreview live_preview;
	private readonly IWorkspaceService workspace;
	public StraightenEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		live_preview = services.GetService<ILivePreview> ();
		workspace = services.GetService<IWorkspaceService> ();
		EffectData = new StraightenData ();
	}

	public override Task<bool> LaunchConfiguration ()
		=> chrome.LaunchSimpleEffectDialog (this, workspace);

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI roi)
	{
		RectangleI bounds = live_preview.RenderBounds;
		(double sin, double cos) = Math.SinCos (Data.Angle * Math.PI / 180);

		// The rotated image must cover all corners.
		double scale = cos + Math.Abs (sin) * Math.Max (
			(double) bounds.Width / bounds.Height,
			(double) bounds.Height / bounds.Width);

		double centerX = bounds.X + bounds.Width / 2d;
		double centerY = bounds.Y + bounds.Height / 2d;
		int width = source.Width;

		ReadOnlySpan<ColorBgra> sourceData = source.GetReadOnlyPixelData ();
		Span<ColorBgra> destinationData = destination.GetPixelData ();

		for (int y = roi.Top; y <= roi.Bottom; y++) {
			for (int x = roi.Left; x <= roi.Right; x++) {

				double relativeX = (x + 0.5 - centerX) / scale;
				double relativeY = (y + 0.5 - centerY) / scale;

				// The position of the center of a pixel is a whole number here.
				double sourceX = relativeX * cos - relativeY * sin + centerX - 0.5;
				double sourceY = relativeX * sin + relativeY * cos + centerY - 0.5;

				destinationData[y * width + x] = Data.Sampling switch {
					StraightenSampling.NearestNeighbor => GetPixel (sourceData, width, bounds, (int) Math.Round (sourceX), (int) Math.Round (sourceY)),
					StraightenSampling.Bilinear => Interpolate (sourceData, width, bounds, sourceX, sourceY, isCubic: false),
					_ => Interpolate (sourceData, width, bounds, sourceX, sourceY, isCubic: true),
				};
			}
		}
	}

	private static ColorBgra GetPixel (ReadOnlySpan<ColorBgra> pixels, int width, RectangleI bounds, int x, int y)
		=> pixels[Math.Clamp (y, bounds.Top, bounds.Bottom) * width + Math.Clamp (x, bounds.Left, bounds.Right)];

	private static ColorBgra Interpolate (ReadOnlySpan<ColorBgra> pixels, int width, RectangleI bounds, double x, double y, bool isCubic)
	{
		int left = (int) Math.Floor (x);
		int top = (int) Math.Floor (y);
		Span<double> weightsX = stackalloc double[4];
		Span<double> weightsY = stackalloc double[4];
		SetWeights (weightsX, x - left, isCubic);
		SetWeights (weightsY, y - top, isCubic);

		double blue = 0, green = 0, red = 0, alpha = 0;

		for (int i = 0; i < 4; i++) {
			for (int j = 0; j < 4; j++) {
				double weight = weightsY[i] * weightsX[j];
				if (weight == 0)
					continue;
				ColorBgra color = GetPixel (pixels, width, bounds, left + j - 1, top + i - 1);
				blue += weight * color.B;
				green += weight * color.G;
				red += weight * color.R;
				alpha += weight * color.A;
			}
		}

		// Cubic interpolation can exceed the original values, but the colors are premultiplied.
		alpha = Math.Clamp (alpha, 0, 255);
		return ColorBgra.FromBgra (
			(byte) (Math.Clamp (blue, 0, alpha) + 0.5),
			(byte) (Math.Clamp (green, 0, alpha) + 0.5),
			(byte) (Math.Clamp (red, 0, alpha) + 0.5),
			(byte) (alpha + 0.5));
	}

	/// <summary>
	/// Calculates the influence of the pixels at the positions -1, 0, 1 and 2.
	/// </summary>
	private static void SetWeights (Span<double> weights, double position, bool isCubic)
	{
		if (!isCubic) {
			weights[0] = 0;
			weights[1] = 1 - position;
			weights[2] = position;
			weights[3] = 0;
			return;
		}

		// Catmull-Rom spline
		double square = position * position;
		double cube = square * position;
		weights[0] = (-cube + 2 * square - position) / 2;
		weights[1] = (3 * cube - 5 * square + 2) / 2;
		weights[2] = (-3 * cube + 4 * square + position) / 2;
		weights[3] = (cube - square) / 2;
	}

	public sealed class StraightenData : EffectData
	{
		[Caption ("Angle")]
		[MinimumValue (-45), MaximumValue (45), IncrementValue (0.1), DigitsValue (2)]
		public double Angle { get; set; } = 0;

		[Caption ("Sampling")]
		public StraightenSampling Sampling { get; set; } = StraightenSampling.Bicubic;

		[Skip]
		public override bool IsDefault => Angle == 0;
	}

	public enum StraightenSampling
	{
		[Caption ("Bicubic")] Bicubic,
		[Caption ("Bilinear")] Bilinear,
		[Caption ("Nearest Neighbor")] NearestNeighbor,
	}
}
