using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Replaces each pixel with the average of a square around it.
/// </summary>
public sealed class SquareBlurEffect : BaseEffect
{
	public override string Icon => Resources.Icons.EffectsBlursGaussianBlur;

	public sealed override bool IsTileable => false;

	public override string Name => Translations.GetString ("Square Blur");

	public override bool IsConfigurable => true;

	public override string EffectMenuCategory => Translations.GetString ("Blurs");

	public SquareBlurData Data => (SquareBlurData) EffectData!; // NRT - Set in constructor

	private readonly IChromeService chrome;
	private readonly ISystemService system;
	private readonly IWorkspaceService workspace;
	public SquareBlurEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		system = services.GetService<ISystemService> ();
		workspace = services.GetService<IWorkspaceService> ();
		EffectData = new SquareBlurData ();
	}

	public override Task<bool> LaunchConfiguration ()
		=> chrome.LaunchSimpleEffectDialog (this, workspace);

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI roi)
	{
		if (Data.IsDefault) {
			source.CopyArea (destination, roi);
			return;
		}

		int radius = Data.Radius;
		int sourceWidth = source.Width;
		int threads = system.RenderThreads;
		ParallelOptions options = new () { MaxDegreeOfParallelism = threads };

		// Brighter tones have more influence on the average if the exponent is above 1,
		// and darker tones have more influence if it is below 1.
		double exponent = Data.GammaBoost >= 0 ? 1 + Data.GammaBoost : 1 / (1 - Data.GammaBoost);
		float inverseExponent = (float) (1 / exponent);
		float[] table = new float[256];
		for (int i = 0; i < table.Length; i++)
			table[i] = (float) Math.Pow (i / 255d, exponent);

		RectangleI area = source.GetSurroundingArea (roi, radius);
		int length = area.Width * area.Height;
		float[] blue = new float[length];
		float[] green = new float[length];
		float[] red = new float[length];
		float[] alpha = new float[length];

		Parallel.For (0, area.Height, options, y => {
			ReadOnlySpan<ColorBgra> row = source.GetReadOnlyPixelData ().Slice ((area.Top + y) * sourceWidth + area.Left, area.Width);
			for (int x = 0; x < row.Length; x++) {
				ColorBgra color = row[x].ToStraightAlpha ();
				int index = y * area.Width + x;
				blue[index] = table[color.B] * color.A;
				green[index] = table[color.G] * color.A;
				red[index] = table[color.R] * color.A;
				alpha[index] = color.A;
			}
		});

		foreach (float[] channel in new[] { blue, green, red, alpha })
			BoxBlur.Apply (channel, area.Width, area.Height, radius, threads);

		Parallel.For (roi.Top, roi.Bottom + 1, options, y => {
			Span<ColorBgra> row = destination.GetPixelData ().Slice (y * sourceWidth, sourceWidth);
			for (int x = roi.Left; x <= roi.Right; x++) {
				int index = (y - area.Top) * area.Width + (x - area.Left);
				byte opacity = ToByte (alpha[index]);
				row[x] =
					opacity == 0
					? ColorBgra.Zero
					: ColorBgra.FromBgra (
						GetChannel (blue[index] / alpha[index]),
						GetChannel (green[index] / alpha[index]),
						GetChannel (red[index] / alpha[index]),
						opacity).ToPremultipliedAlpha ();
			}
		});

		// === Methods ===

		byte GetChannel (float value)
			=> ToByte (255 * (inverseExponent == 1 ? value : MathF.Pow (Math.Max (0, value), inverseExponent)));
	}

	private static byte ToByte (float value)
		=> (byte) Math.Clamp (value + 0.5f, 0, 255);

	public sealed class SquareBlurData : EffectData
	{
		[Caption ("Radius")]
		[MinimumValue (0), MaximumValue (200)]
		public int Radius { get; set; } = 5;

		[Caption ("Gamma Boost")]
		[MinimumValue (-3), MaximumValue (3)]
		public double GammaBoost { get; set; } = 0;

		[Skip]
		public override bool IsDefault => Radius == 0;
	}
}
