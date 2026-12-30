using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Reduces the number of colors with a regular pattern.
/// </summary>
public sealed class OrderedDitherEffect : BaseEffect
{
	public override string Icon => Resources.Icons.EffectsColorOrderedDither;

	public sealed override bool IsTileable => true;

	public override string Name => Translations.GetString ("Ordered Dither");

	public override bool IsConfigurable => true;

	public override string EffectMenuCategory => Translations.GetString ("Color");

	public OrderedDitherData Data => (OrderedDitherData) EffectData!; // NRT - Set in constructor

	private readonly IChromeService chrome;
	private readonly IWorkspaceService workspace;
	public OrderedDitherEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		workspace = services.GetService<IWorkspaceService> ();
		EffectData = new OrderedDitherData ();
	}

	public override Task<bool> LaunchConfiguration ()
		=> chrome.LaunchSimpleEffectDialog (this, workspace);

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI roi)
	{
		DitherMatrix matrix = DitherMatrix.Get (Data.Matrix, Data.Seed.Value);
		int steps = Data.Levels - 1;
		double strength = Data.Strength / 100d;
		int width = source.Width;

		ReadOnlySpan<ColorBgra> sourceData = source.GetReadOnlyPixelData ();
		Span<ColorBgra> destinationData = destination.GetPixelData ();

		for (int y = roi.Top; y <= roi.Bottom; y++) {
			for (int x = roi.Left; x <= roi.Right; x++) {

				ColorBgra original = sourceData[y * width + x];
				if (original.A == 0) {
					destinationData[y * width + x] = original;
					continue;
				}

				ColorBgra straight = original.ToStraightAlpha ();
				double threshold = matrix.GetThreshold (x, y);
				ColorBgra dithered = ColorBgra.FromBgra (
					Reduce (straight.B, threshold),
					Reduce (straight.G, threshold),
					Reduce (straight.R, threshold),
					straight.A).ToPremultipliedAlpha ();

				destinationData[y * width + x] = strength >= 1 ? dithered : ColorBgra.Lerp (original, dithered, strength);
			}
		}

		byte Reduce (byte value, double threshold)
		{
			double level = Math.Min (steps, Math.Floor (value / 255d * steps + threshold));
			return (byte) Math.Round (level * 255 / steps);
		}
	}

	public sealed class OrderedDitherData : EffectData
	{
		[Caption ("Matrix")]
		public DitherMatrixType Matrix { get; set; } = DitherMatrixType.Bayer8x8;

		// Translators: The number of values for each of the colors red, green and blue
		[Caption ("Levels")]
		[MinimumValue (2), MaximumValue (32)]
		public int Levels { get; set; } = 2;

		[Caption ("Strength")]
		[MinimumValue (0), MaximumValue (100)]
		public int Strength { get; set; } = 100;

		// Translators: This has an effect on the noise patterns only.
		[Caption ("Random Noise")]
		public RandomSeed Seed { get; set; } = new (0);

		[Skip]
		public override bool IsDefault => Strength == 0;
	}
}
