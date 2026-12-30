using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

public sealed class HighlightsShadowsEffect : BaseEffect
{
	public override string Icon => Resources.Icons.AdjustmentsBrightnessContrast;

	public sealed override bool IsTileable => false;

	public override string Name => Translations.GetString ("Highlights / Shadows");

	public override bool IsConfigurable => true;

	public HighlightsShadowsData Data => (HighlightsShadowsData) EffectData!; // NRT - Set in constructor

	private readonly IChromeService chrome;
	private readonly ISystemService system;
	private readonly IWorkspaceService workspace;
	public HighlightsShadowsEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		system = services.GetService<ISystemService> ();
		workspace = services.GetService<IWorkspaceService> ();
		EffectData = new HighlightsShadowsData ();
	}

	public override Task<bool> LaunchConfiguration ()
		=> chrome.LaunchSimpleEffectDialog (this, workspace);

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI roi)
	{
		if (Data.IsDefault) {
			source.CopyArea (destination, roi);
			return;
		}

		float shadows = Data.Shadows / 100f;
		float highlights = Data.Highlights / 100f;
		float clarity = Data.Clarity / 100f;

		int sourceWidth = source.Width;
		int threads = system.RenderThreads;
		ParallelOptions options = new () { MaxDegreeOfParallelism = threads };

		// Calculate the average brightness around each pixel. This decides whether the pixel is part
		// of a bright or a dark area, so that the contrast between neighboring pixels is preserved.
		RectangleI area = source.GetSurroundingArea (roi, Data.Radius);
		float[] average = new float[area.Width * area.Height];
		float[] weights = new float[area.Width * area.Height];

		Parallel.For (0, area.Height, options, y => {
			ReadOnlySpan<ColorBgra> row = source.GetReadOnlyPixelData ().Slice ((area.Top + y) * sourceWidth + area.Left, area.Width);
			for (int x = 0; x < row.Length; x++) {
				// The color channels are premultiplied, so this is weighted by the opacity.
				average[y * area.Width + x] = GetBrightness (row[x].R, row[x].G, row[x].B) / 255f;
				weights[y * area.Width + x] = row[x].A / 255f;
			}
		});

		BoxBlur.ApplySmooth (average, area.Width, area.Height, Data.Radius, threads);
		BoxBlur.ApplySmooth (weights, area.Width, area.Height, Data.Radius, threads);

		Parallel.For (roi.Top, roi.Bottom + 1, options, y => {

			ReadOnlySpan<ColorBgra> sourceRow = source.GetReadOnlyPixelData ().Slice (y * sourceWidth, sourceWidth);
			Span<ColorBgra> destinationRow = destination.GetPixelData ().Slice (y * sourceWidth, sourceWidth);

			for (int x = roi.Left; x <= roi.Right; x++) {

				ColorBgra color = sourceRow[x].ToStraightAlpha ();

				if (color.A == 0) {
					destinationRow[x] = ColorBgra.Zero;
					continue;
				}

				int index = (y - area.Top) * area.Width + (x - area.Left);
				float surroundings = average[index] / weights[index];
				float brightness = GetBrightness (color.R, color.G, color.B) / 255f;

				float strength =
					shadows * (1 - SmoothStep (0f, 0.7f, surroundings)) +
					highlights * SmoothStep (0.3f, 1f, surroundings);

				// This curve leaves black and white unchanged, and is steepest in the darkest areas.
				float gain = MathF.Pow (2, 2.2f * strength);
				float adjusted = brightness * gain / (1 + (gain - 1) * brightness);

				// Increase or decrease the difference from the surroundings, mostly in the midtones.
				adjusted += clarity * 0.8f * (brightness - surroundings) * 4 * adjusted * (1 - adjusted);

				destinationRow[x] = SetBrightness (color, brightness, Math.Clamp (adjusted, 0, 1)).ToPremultipliedAlpha ();
			}
		});
	}

	private static float GetBrightness (byte red, byte green, byte blue)
		=> 0.299f * red + 0.587f * green + 0.114f * blue;

	private static float SmoothStep (float start, float end, float value)
	{
		float t = Math.Clamp ((value - start) / (end - start), 0, 1);
		return t * t * (3 - 2 * t);
	}

	private static ColorBgra SetBrightness (ColorBgra color, float oldBrightness, float newBrightness)
	{
		if (oldBrightness <= 0)
			return color;

		float scale = newBrightness / oldBrightness;
		float target = 255 * newBrightness;
		float red = color.R * scale;
		float green = color.G * scale;
		float blue = color.B * scale;

		// Reduce the saturation if a channel would exceed its maximum, so that the hue does not change.
		float maximum = Math.Max (red, Math.Max (green, blue));
		if (maximum > 255) {
			float factor = (255 - target) / (maximum - target);
			red = target + (red - target) * factor;
			green = target + (green - target) * factor;
			blue = target + (blue - target) * factor;
		}

		return ColorBgra.FromBgraClamped (blue + 0.5f, green + 0.5f, red + 0.5f, color.A);
	}

	public sealed class HighlightsShadowsData : EffectData
	{
		[Caption ("Highlights")]
		[MinimumValue (-100), MaximumValue (100)]
		public int Highlights { get; set; } = 0;

		[Caption ("Shadows")]
		[MinimumValue (-100), MaximumValue (100)]
		public int Shadows { get; set; } = 0;

		[Caption ("Clarity")]
		[MinimumValue (-100), MaximumValue (100)]
		public int Clarity { get; set; } = 0;

		[Caption ("Radius")]
		[MinimumValue (1), MaximumValue (200)]
		public int Radius { get; set; } = 40;

		[Skip]
		public override bool IsDefault => Highlights == 0 && Shadows == 0 && Clarity == 0;
	}
}
