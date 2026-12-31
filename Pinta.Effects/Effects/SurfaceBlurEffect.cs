using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Blurs areas with similar colors, and keeps the edges between different colors.
/// </summary>
public sealed class SurfaceBlurEffect : BaseEffect
{
	public override string Icon => Resources.Icons.EffectsBlursSurfaceBlur;

	public sealed override bool IsTileable => true;

	public override string Name => Translations.GetString ("Surface Blur");

	public override bool IsConfigurable => true;

	public override string EffectMenuCategory => Translations.GetString ("Blurs");

	public SurfaceBlurData Data => (SurfaceBlurData) EffectData!; // NRT - Set in constructor

	private readonly IChromeService chrome;
	private readonly IWorkspaceService workspace;
	public SurfaceBlurEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		workspace = services.GetService<IWorkspaceService> ();
		EffectData = new SurfaceBlurData ();
	}

	public override Task<bool> LaunchConfiguration ()
		=> chrome.LaunchSimpleEffectDialog (this, workspace);

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI roi)
		=> CircularWindow.Render (
			new Histogram (Data.Threshold),
			Data.Radius,
			GetRenderData (() => CircularWindow.GetStraightColors (source)),
			source,
			destination,
			roi);

	private readonly struct Histogram : CircularWindow.IContent
	{
		private const int Values = 256;

		// The histograms are weighted by the opacity of the pixels.
		private readonly int[] blue = new int[Values];
		private readonly int[] green = new int[Values];
		private readonly int[] red = new int[Values];

		/// <summary>
		/// The influence of a pixel, depending on its difference from the center.
		/// </summary>
		private readonly float[] influence;

		public Histogram (int threshold)
		{
			float limit = 2.5f * threshold;
			int count = Math.Min (Values, (int) MathF.Ceiling (limit));

			influence = new float[count];
			for (int i = 0; i < count; i++)
				influence[i] = 1 - i / limit;
		}

		public void Clear ()
		{
			Array.Clear (blue);
			Array.Clear (green);
			Array.Clear (red);
		}

		public void Add (ColorBgra color)
		{
			blue[color.B] += color.A;
			green[color.G] += color.A;
			red[color.R] += color.A;
		}

		public void Remove (ColorBgra color)
		{
			blue[color.B] -= color.A;
			green[color.G] -= color.A;
			red[color.R] -= color.A;
		}

		public ColorBgra GetResult (ColorBgra center, ColorBgra original)
			=>
				center.A == 0
				? ColorBgra.Zero
				: ColorBgra.FromBgra (
					GetAverage (blue, center.B),
					GetAverage (green, center.G),
					GetAverage (red, center.R),
					center.A)
				.ToPremultipliedAlpha ();

		private byte GetAverage (int[] histogram, int center)
		{
			int first = Math.Max (0, center - influence.Length + 1);
			int last = Math.Min (Values - 1, center + influence.Length - 1);

			float sum = 0;
			float totalWeight = 0;

			for (int value = first; value <= last; value++) {
				float weight = histogram[value] * influence[Math.Abs (value - center)];
				sum += weight * value;
				totalWeight += weight;
			}

			return (byte) Math.Clamp (sum / totalWeight + 0.5f, 0, 255);
		}
	}

	public sealed class SurfaceBlurData : EffectData
	{
		[Caption ("Radius")]
		[MinimumValue (1), MaximumValue (100)]
		public int Radius { get; set; } = 6;

		[Caption ("Threshold")]
		[MinimumValue (1), MaximumValue (100)]
		public int Threshold { get; set; } = 15;
	}
}
