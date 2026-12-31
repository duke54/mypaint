using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Removes small spots, for example dust on a scanned photo. All other details stay sharp.
/// </summary>
public sealed class RemoveDustEffect (IServiceProvider services) : OptionsEffect<RemoveDustEffect.RemoveDustData> (services)
{
	public override string Icon => Resources.Icons.EffectsPhotoRemoveDust;

	public override string Name => Translations.GetString ("Remove Dust");

	public override string EffectMenuCategory => Translations.GetString ("Photo");

	public override bool IsTileable => false;

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		ColorBgra[] colors = CircularWindow.GetStraightColors (source);
		ParallelAreas.ForRows (area, Threads, part => CircularWindow.Render (new PercentileWindow (50), Data.Radius, colors, source, destination, part));

		// A spot that is only slightly larger than the limit would otherwise get a hard edge.
		const float TRANSITION = 0.5f;
		float threshold = Math.Max (0.5f, Data.Threshold);
		DustColor dust = Data.Dust;

		PixelRows.Render (source, destination, area, Threads, (_, sourceRow, destinationRow) => {
			for (int i = 0; i < sourceRow.Length; i++) {

				ColorBgra original = sourceRow[i];
				ColorBgra median = destinationRow[i];

				int difference = GetLargest (original.B - median.B, original.G - median.G, original.R - median.R);
				bool isDust = dust switch {
					DustColor.Dark => difference < 0,
					DustColor.Light => difference > 0,
					_ => true,
				};

				float share = isDust ? Math.Clamp ((Math.Abs (difference) - threshold) / (threshold * TRANSITION), 0, 1) : 0;
				destinationRow[i] = ColorBgra.Lerp (original, median, share);
			}
		});

		static int GetLargest (int a, int b, int c)
		{
			int result = Math.Abs (a) > Math.Abs (b) ? a : b;
			return Math.Abs (c) > Math.Abs (result) ? c : result;
		}
	}

	public enum DustColor
	{
		[Caption ("Dark and Light Spots")]
		All,

		[Caption ("Only Dark Spots")]
		Dark,

		[Caption ("Only Light Spots")]
		Light,
	}

	public sealed class RemoveDustData : EffectData
	{
		[Caption ("Radius")]
		[MinimumValue (1), MaximumValue (50)]
		public int Radius { get; set; } = 4;

		[Caption ("Threshold")]
		[Hint ("Spots must differ from their surroundings by more than this value.")]
		[MinimumValue (0), MaximumValue (255)]
		public int Threshold { get; set; } = 20;

		[Caption ("Removed Spots")]
		public DustColor Dust { get; set; } = DustColor.All;
	}
}
