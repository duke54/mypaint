using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Changes the edges of the image, so that copies of it can be placed next to each other without visible borders.
/// </summary>
public sealed class SeamlessTextureEffect (IServiceProvider services) : OptionsEffect<SeamlessTextureEffect.SeamlessTextureData> (services)
{
	private readonly ILivePreview live_preview = services.GetService<ILivePreview> ();

	public override string Icon => Resources.Icons.EffectsDistortSeamlessTexture;

	public override string Name => Translations.GetString ("Seamless Texture");

	public override string EffectMenuCategory => Translations.GetString ("Distort");

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		int canvasWidth = source.Width;
		RectangleI bounds = live_preview.RenderBounds;
		int width = bounds.Width;
		int height = bounds.Height;
		double blend = Data.Blend / 200d;
		bool horizontal = Data.Direction != SeamlessDirection.Vertical;
		bool vertical = Data.Direction != SeamlessDirection.Horizontal;

		PixelRows.Render (source, destination, area, 1, (row, _, destinationRow) => {

			ReadOnlySpan<ColorBgra> data = source.GetReadOnlyPixelData ();
			int y = row - bounds.Top;
			if (Data.ShowEdges)
				y = (y + height / 2) % height;

			double weightY = vertical ? GetWeight (y, height) : 1;

			for (int i = 0; i < destinationRow.Length; i++) {

				int x = area.Left + i - bounds.Left;
				if (Data.ShowEdges)
					x = (x + width / 2) % width;

				double weightX = horizontal ? GetWeight (x, width) : 1;

				// At the edges, the image is replaced by its middle, which has no border there.
				int otherX = (x + width / 2) % width;
				int otherY = (y + height / 2) % height;
				ColorBgra top = Mix (data, x, otherX, y, weightX);
				destinationRow[i] = weightY == 1 ? top : ColorBgra.Lerp (Mix (data, x, otherX, otherY, weightX), top, weightY);
			}
		});

		ColorBgra Mix (ReadOnlySpan<ColorBgra> data, int x, int otherX, int y, double weight)
		{
			ReadOnlySpan<ColorBgra> row = data.Slice ((y + bounds.Top) * canvasWidth + bounds.Left, width);
			return weight == 1 ? row[x] : ColorBgra.Lerp (row[otherX], row[x], weight);
		}

		double GetWeight (int position, int size)
		{
			double distance = Math.Min (position, size - 1 - position) / (blend * size);
			double limited = Math.Clamp (distance, 0, 1);
			return limited * limited * (3 - 2 * limited);
		}
	}

	public enum SeamlessDirection
	{
		[Caption ("Horizontal and Vertical")]
		Both,

		Horizontal,
		Vertical,
	}

	public sealed class SeamlessTextureData : EffectData
	{
		[Caption ("Direction")]
		public SeamlessDirection Direction { get; set; } = SeamlessDirection.Both;

		[Caption ("Width of the Changed Edge (Percent)")]
		[MinimumValue (1), MaximumValue (50)]
		public int Blend { get; set; } = 40;

		[Caption ("Show the Edges in the Middle of the Image")]
		public bool ShowEdges { get; set; } = false;
	}
}
