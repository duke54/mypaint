using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Replaces each pixel by the darkest or brightest values of the surrounding pixels.
/// </summary>
public sealed class MorphologyEffect : BaseEffect
{
	public override string Icon => Resources.Icons.EffectsDistortMorphology;

	public sealed override bool IsTileable => false;

	public override string Name => Translations.GetString ("Morphology");

	public override bool IsConfigurable => true;

	public override string EffectMenuCategory => Translations.GetString ("Distort");

	public MorphologyData Data => (MorphologyData) EffectData!; // NRT - Set in constructor

	private readonly IChromeService chrome;
	private readonly ISystemService system;
	private readonly IWorkspaceService workspace;
	public MorphologyEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		system = services.GetService<ISystemService> ();
		workspace = services.GetService<IWorkspaceService> ();
		EffectData = new MorphologyData ();
	}

	public override Task<bool> LaunchConfiguration ()
		=> chrome.LaunchSimpleEffectDialog (this, workspace);

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI roi)
	{
		ParallelOptions options = new () { MaxDegreeOfParallelism = system.RenderThreads };

		int windowWidth = Data.Width;
		int windowHeight = Data.Linked ? Data.Width : Data.Height;
		bool isErosion = Data.Mode == MorphologyMode.Erode;
		int width = source.Width;

		RectangleI area = source.GetSurroundingArea (roi, Math.Max (windowWidth, windowHeight));

		// The window is a rectangle, so that rows and columns can be processed one after the other.
		ColorBgra[] rows = new ColorBgra[area.Width * area.Height];

		Parallel.For (0, area.Height, options, y => {
			ReadOnlySpan<ColorBgra> input = source.GetReadOnlyPixelData ().Slice ((area.Top + y) * width + area.Left, area.Width);
			SearchLine (input, rows.AsSpan (y * area.Width, area.Width), windowWidth, isErosion);
		});

		Parallel.For (roi.Left, roi.Right + 1, options, x => {

			ColorBgra[] input = new ColorBgra[area.Height];
			ColorBgra[] output = new ColorBgra[area.Height];

			for (int y = 0; y < area.Height; y++)
				input[y] = rows[y * area.Width + x - area.Left];

			SearchLine (input, output, windowHeight, isErosion);

			Span<ColorBgra> pixels = destination.GetPixelData ();
			for (int y = roi.Top; y <= roi.Bottom; y++)
				pixels[y * width + x] = output[y - area.Top];
		});
	}

	/// <summary>
	/// Finds the smallest or largest values in a window around each position. The channels are independent.
	/// </summary>
	private static void SearchLine (ReadOnlySpan<ColorBgra> input, Span<ColorBgra> output, int window, bool findSmallest)
	{
		int before = (window - 1) / 2;
		int after = window / 2;
		Span<byte> values = new byte[input.Length];
		Span<byte> results = new byte[input.Length];

		// Positions with values that can still become the result
		int[] candidates = new int[input.Length];

		for (int channel = 0; channel < 4; channel++) {

			for (int i = 0; i < input.Length; i++) {
				byte value = channel switch { 0 => input[i].B, 1 => input[i].G, 2 => input[i].R, _ => input[i].A };
				values[i] = findSmallest ? value : (byte) (255 - value);
			}

			int first = 0;
			int count = 0;
			int next = 0;

			for (int i = 0; i < input.Length; i++) {

				for (; next < input.Length && next <= i + after; next++) {
					while (count > first && values[candidates[count - 1]] >= values[next])
						count--;
					candidates[count++] = next;
				}

				while (candidates[first] < i - before)
					first++;

				results[i] = values[candidates[first]];
			}

			for (int i = 0; i < input.Length; i++) {
				byte value = findSmallest ? results[i] : (byte) (255 - results[i]);
				uint mask = 0xFFu << (8 * channel);
				output[i] = ColorBgra.FromUInt32 ((output[i].BGRA & ~mask) | ((uint) value << (8 * channel)));
			}
		}
	}

	public sealed class MorphologyData : EffectData
	{
		[Caption ("Mode")]
		public MorphologyMode Mode { get; set; } = MorphologyMode.Erode;

		[Caption ("Width")]
		[MinimumValue (1), MaximumValue (100)]
		public int Width { get; set; } = 3;

		[Caption ("Height")]
		[MinimumValue (1), MaximumValue (100)]
		public int Height { get; set; } = 3;

		// Translators: If this is active, the height is the same as the width.
		[Caption ("Linked")]
		public bool Linked { get; set; } = true;

		[Skip]
		public override bool IsDefault => Width == 1 && (Linked || Height == 1);
	}

	public enum MorphologyMode
	{
		[Caption ("Erode")] Erode,
		[Caption ("Dilate")] Dilate,
	}
}
