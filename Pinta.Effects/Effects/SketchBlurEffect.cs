using System;
using System.Runtime.Intrinsics;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Creates patches with a uniform color that look like the strokes of a brush.
/// </summary>
public sealed class SketchBlurEffect : BaseEffect
{
	public override string Icon => Resources.Icons.EffectsBlursSketchBlur;

	public sealed override bool IsTileable => true;

	public override string Name => Translations.GetString ("Sketch Blur");

	public override bool IsConfigurable => true;

	public override string EffectMenuCategory => Translations.GetString ("Blurs");

	public SketchBlurData Data => (SketchBlurData) EffectData!; // NRT - Set in constructor

	private readonly IChromeService chrome;
	private readonly IWorkspaceService workspace;
	public SketchBlurEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		workspace = services.GetService<IWorkspaceService> ();
		EffectData = new SketchBlurData ();
	}

	public override Task<bool> LaunchConfiguration ()
		=> chrome.LaunchSimpleEffectDialog (this, workspace);

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI roi)
	{
		// A higher smoothness includes more pixels that are close to the chosen brightness.
		double range = 0.6 * (Data.Smoothness - 1) / (SketchBlurData.MaximumSmoothness - 1);

		CircularWindow.Render (
			new Histogram (Data.Percentile / 100d, range),
			Data.Radius,
			GetRenderData (() => CircularWindow.GetStraightColors (source)),
			source,
			destination,
			roi);
	}

	/// <summary>
	/// Sorts the pixels by their brightness, and returns the average color of
	/// the pixels around the given percentile.
	/// </summary>
	private struct Histogram (double percentile, double range) : CircularWindow.IContent
	{
		private const int Values = 256;

		// The sum of the colors (weighted by the opacity) and of the opacity for each brightness.
		// Transparent pixels don't have a color. The largest radius has less than 32,000 pixels, so that
		// the sums can't exceed the range of the numbers.
		private readonly Vector128<int>[] sums = new Vector128<int>[Values];
		private readonly int[] counts = new int[Values];

		private readonly int[] opacity = new int[Values];

		private int color_count = 0;
		private int pixel_count = 0;

		public void Clear ()
		{
			Array.Clear (sums);
			Array.Clear (counts);
			Array.Clear (opacity);
			color_count = 0;
			pixel_count = 0;
		}

		public void Add (ColorBgra color)
		{
			opacity[color.A]++;
			pixel_count++;

			if (color.A == 0)
				return;

			int brightness = color.GetIntensityByte ();
			color_count++;
			counts[brightness]++;
			sums[brightness] += GetWeighted (color);
		}

		public void Remove (ColorBgra color)
		{
			opacity[color.A]--;
			pixel_count--;

			if (color.A == 0)
				return;

			int brightness = color.GetIntensityByte ();
			color_count--;
			counts[brightness]--;
			sums[brightness] -= GetWeighted (color);
		}

		private static Vector128<int> GetWeighted (ColorBgra color)
			=> ColorHistogram.Widen (color) * Vector128.Create (color.A, color.A, color.A, 1);

		private readonly byte GetOpacity ()
		{
			if (opacity[255] == pixel_count)
				return 255;

			// The outline of an object depends on the median, so that the percentile only changes the colors.
			Selection selection = new (pixel_count, 0.5, range);
			double sum = 0;
			for (int i = 0; i < Values && !selection.IsComplete; i++)
				sum += i * selection.TakeNext (opacity[i]);

			return (byte) Math.Round (sum / selection.Size);
		}

		public readonly ColorBgra GetResult (ColorBgra center, ColorBgra original)
		{
			byte alpha = GetOpacity ();

			if (alpha == 0)
				return ColorBgra.Zero;

			Selection selection = new (color_count, percentile, range);
			double blueSum = 0;
			double greenSum = 0;
			double redSum = 0;
			double totalWeight = 0;

			for (int i = 0; i < Values && !selection.IsComplete; i++) {

				if (counts[i] == 0)
					continue;

				double part = selection.TakeNext (counts[i]) / counts[i];

				if (part == 0)
					continue;

				blueSum += part * sums[i][0];
				greenSum += part * sums[i][1];
				redSum += part * sums[i][2];
				totalWeight += part * sums[i][3];
			}

			return ColorBgra.FromBgra (
				(byte) Math.Round (blueSum / totalWeight),
				(byte) Math.Round (greenSum / totalWeight),
				(byte) Math.Round (redSum / totalWeight),
				alpha)
				.ToPremultipliedAlpha ();
		}
	}

	/// <summary>
	/// The part of a sorted list that is centered on a percentile.
	/// </summary>
	private struct Selection
	{
		private readonly double start;
		private readonly double end;
		private double position;

		public Selection (int total, double percentile, double range)
		{
			double size = Math.Max (1, range * total);
			start = Math.Clamp (percentile * total - size / 2, 0, total - size);
			end = start + size;
		}

		public readonly double Size => end - start;

		public readonly bool IsComplete => position >= end;

		/// <returns>The number of selected items among the next items in the list.</returns>
		public double TakeNext (int count)
		{
			double first = Math.Max (start, position);
			position += count;
			return Math.Max (0, Math.Min (end, position) - first);
		}
	}

	public sealed class SketchBlurData : EffectData
	{
		internal const int MaximumSmoothness = 10;

		[Caption ("Radius")]
		[MinimumValue (1), MaximumValue (100)]
		public int Radius { get; set; } = 6;

		[Caption ("Percentile")]
		[MinimumValue (0), MaximumValue (100)]
		public int Percentile { get; set; } = 50;

		[Caption ("Smoothness")]
		[MinimumValue (1), MaximumValue (MaximumSmoothness)]
		public int Smoothness { get; set; } = 3;
	}
}
