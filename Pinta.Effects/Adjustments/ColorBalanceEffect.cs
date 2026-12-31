using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Moves the colors towards red or cyan, green or magenta, and blue or yellow,
/// separately for dark, medium, and bright areas.
/// </summary>
public sealed class ColorBalanceEffect : BaseEffect
{
	// The change of a color channel (0 to 1) if a value is 100.
	private const float MAXIMUM_CHANGE = 0.35f;

	public override string Icon => Resources.Icons.AdjustmentsColorBalance;

	public sealed override bool IsTileable => true;

	public override string Name => Translations.GetString ("Color Balance");

	public override bool IsConfigurable => true;

	public ColorBalanceData Data => (ColorBalanceData) EffectData!; // NRT - Set in constructor

	private readonly IChromeService chrome;
	private readonly IWorkspaceService workspace;
	public ColorBalanceEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		workspace = services.GetService<IWorkspaceService> ();
		EffectData = new ColorBalanceData ();
	}

	public override Task<bool> LaunchConfiguration ()
		=> chrome.LaunchSimpleEffectDialog (this, workspace);

	private readonly record struct Rgb (float R, float G, float B)
	{
		public float Brightness => 0.299f * R + 0.587f * G + 0.114f * B;

		public static Rgb operator + (Rgb a, Rgb b) => new (a.R + b.R, a.G + b.G, a.B + b.B);
		public static Rgb operator * (float factor, Rgb a) => new (factor * a.R, factor * a.G, factor * a.B);
	}

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI roi)
	{
		Rgb shadows = MAXIMUM_CHANGE / 100 * new Rgb (Data.ShadowsRed, Data.ShadowsGreen, Data.ShadowsBlue);
		Rgb midtones = MAXIMUM_CHANGE / 100 * new Rgb (Data.MidtonesRed, Data.MidtonesGreen, Data.MidtonesBlue);
		Rgb highlights = MAXIMUM_CHANGE / 100 * new Rgb (Data.HighlightsRed, Data.HighlightsGreen, Data.HighlightsBlue);
		bool keepBrightness = Data.PreserveLuminosity;

		int width = source.Width;
		ReadOnlySpan<ColorBgra> sourceData = source.GetReadOnlyPixelData ();
		Span<ColorBgra> destinationData = destination.GetPixelData ();

		for (int y = roi.Top; y <= roi.Bottom; y++) {
			for (int x = roi.Left; x <= roi.Right; x++) {

				ColorBgra straight = sourceData[y * width + x].ToStraightAlpha ();
				Rgb color = new (straight.R / 255f, straight.G / 255f, straight.B / 255f);

				// Every pixel belongs partly to the shadows, midtones and highlights.
				float bright = color.Brightness;
				float dark = 1 - bright;
				Rgb changed = color + dark * dark * shadows + 4 * dark * bright * midtones + bright * bright * highlights;

				if (keepBrightness)
					changed = SetBrightness (changed, bright);

				destinationData[y * width + x] = ColorBgra.FromBgra (
					ToByte (changed.B),
					ToByte (changed.G),
					ToByte (changed.R),
					straight.A).ToPremultipliedAlpha ();
			}
		}

		static byte ToByte (float value)
			=> (byte) (Math.Clamp (value, 0, 1) * 255 + 0.5f);
	}

	/// <summary>
	/// Changes the brightness without changing the hue. If the color can't be shown with this brightness,
	/// the saturation is reduced.
	/// </summary>
	private static Rgb SetBrightness (Rgb color, float brightness)
	{
		float difference = brightness - color.Brightness;
		Rgb result = color + new Rgb (difference, difference, difference);

		float minimum = Math.Min (result.R, Math.Min (result.G, result.B));
		float maximum = Math.Max (result.R, Math.Max (result.G, result.B));

		float saturation = 1;
		if (minimum < 0)
			saturation = Math.Min (saturation, brightness / (brightness - minimum));
		if (maximum > 1)
			saturation = Math.Min (saturation, (1 - brightness) / (maximum - brightness));

		Rgb gray = new (brightness, brightness, brightness);
		return (1 - saturation) * gray + saturation * result;
	}

	public sealed class ColorBalanceData : EffectData
	{
		[Caption ("Shadows: Cyan - Red")]
		[MinimumValue (-100), MaximumValue (100)]
		public int ShadowsRed { get; set; } = 0;

		[Caption ("Shadows: Magenta - Green")]
		[MinimumValue (-100), MaximumValue (100)]
		public int ShadowsGreen { get; set; } = 0;

		[Caption ("Shadows: Yellow - Blue")]
		[MinimumValue (-100), MaximumValue (100)]
		public int ShadowsBlue { get; set; } = 0;

		[Caption ("Midtones: Cyan - Red")]
		[MinimumValue (-100), MaximumValue (100)]
		public int MidtonesRed { get; set; } = 0;

		[Caption ("Midtones: Magenta - Green")]
		[MinimumValue (-100), MaximumValue (100)]
		public int MidtonesGreen { get; set; } = 0;

		[Caption ("Midtones: Yellow - Blue")]
		[MinimumValue (-100), MaximumValue (100)]
		public int MidtonesBlue { get; set; } = 0;

		[Caption ("Highlights: Cyan - Red")]
		[MinimumValue (-100), MaximumValue (100)]
		public int HighlightsRed { get; set; } = 0;

		[Caption ("Highlights: Magenta - Green")]
		[MinimumValue (-100), MaximumValue (100)]
		public int HighlightsGreen { get; set; } = 0;

		[Caption ("Highlights: Yellow - Blue")]
		[MinimumValue (-100), MaximumValue (100)]
		public int HighlightsBlue { get; set; } = 0;

		[Caption ("Preserve Luminosity")]
		public bool PreserveLuminosity { get; set; } = true;

		[Skip]
		public override bool IsDefault =>
			ShadowsRed == 0 && ShadowsGreen == 0 && ShadowsBlue == 0 &&
			MidtonesRed == 0 && MidtonesGreen == 0 && MidtonesBlue == 0 &&
			HighlightsRed == 0 && HighlightsGreen == 0 && HighlightsBlue == 0;
	}
}
