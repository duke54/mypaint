using System;
using System.Collections.Immutable;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Draws rays that start at a light source, like sunlight that is seen between clouds or trees.
/// </summary>
public sealed class LightRaysEffect (IServiceProvider services) : OptionsEffect<LightRaysEffect.LightRaysData> (services)
{
	private readonly ILivePreview live_preview = services.GetService<ILivePreview> ();

	public override string Icon => Resources.Icons.EffectsRenderLightRays;

	public override string Name => Translations.GetString ("Light Rays");

	public override string EffectMenuCategory => Translations.GetString ("Render");

	private const int RAY_TABLE_LENGTH = 4096;

	private sealed record RayTable (ImmutableArray<float> Strengths);

	/// <summary>
	/// Returns the strength of the light for all directions.
	/// </summary>
	private RayTable CreateRays ()
	{
		Random random = new (Data.Seed.Value);
		float[] result = new float[RAY_TABLE_LENGTH];
		double width = Math.PI / Data.Rays;

		for (int i = 0; i < Data.Rays; i++) {
			double angle = 2 * Math.PI * (i + random.NextDouble ()) / Data.Rays;
			double strength = 0.3 + 0.7 * random.NextDouble ();
			double rayWidth = width * (0.4 + random.NextDouble ());

			for (int j = 0; j < RAY_TABLE_LENGTH; j++) {
				double distance = Math.Abs (2 * Math.PI * j / RAY_TABLE_LENGTH - angle);
				distance = Math.Min (distance, 2 * Math.PI - distance) / rayWidth;
				result[j] += (float) (strength * Math.Exp (-distance * distance * 2));
			}
		}

		return new ([.. result]);
	}

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		RectangleI bounds = live_preview.RenderBounds;
		double centerX = bounds.Left + bounds.Width * (1 + Data.Center.Horizontal) / 2;
		double centerY = bounds.Top + bounds.Height * (1 + Data.Center.Vertical) / 2;
		double length = Math.Max (1, Data.Length / 100d * Math.Sqrt (bounds.Width * (double) bounds.Width + bounds.Height * (double) bounds.Height));
		float strength = Data.Strength / 50f;
		ColorBgra color = Data.Color.ToColorBgra ().ToStraightAlpha ();

		if (Data.Source == RaySource.Image) {
			RenderImageRays ();
			return;
		}

		ImmutableArray<float> rays = GetRenderData (CreateRays).Strengths;

		PixelRows.Render (source, destination, area, 1, (y, sourceRow, destinationRow) => {
			for (int i = 0; i < sourceRow.Length; i++) {

				double offsetX = area.Left + i + 0.5 - centerX;
				double offsetY = y + 0.5 - centerY;
				double distance = Math.Sqrt (offsetX * offsetX + offsetY * offsetY) / length;

				float light = 0;
				if (distance < 1) {
					double position = (Math.Atan2 (offsetY, offsetX) / (2 * Math.PI) + 1) % 1 * RAY_TABLE_LENGTH;
					int index = (int) position;
					float fraction = (float) (position - index);
					float ray = rays[index % RAY_TABLE_LENGTH] * (1 - fraction) + rays[(index + 1) % RAY_TABLE_LENGTH] * fraction;
					float fading = (float) ((1 - distance) * (1 - distance));
					light = strength * ray * fading;
				}

				destinationRow[i] = AddLight (sourceRow[i], light);
			}
		});

		void RenderImageRays ()
		{
			const int SAMPLES = 80;

			int width = source.Width;
			int height = source.Height;
			float threshold = Data.Threshold * 2.55f;
			float scale = 2f / SAMPLES / Math.Max (1, 255 - threshold);
			double reach = Data.Length / 100d;

			PixelRows.Render (source, destination, area, 1, (y, sourceRow, destinationRow) => {

				ReadOnlySpan<ColorBgra> data = source.GetReadOnlyPixelData ();

				for (int i = 0; i < sourceRow.Length; i++) {

					double x = area.Left + i;
					double stepX = (centerX - x) * reach / SAMPLES;
					double stepY = (centerY - y) * reach / SAMPLES;
					float light = 0;

					// The light of all bright pixels between this pixel and the light source is added.
					for (int j = 1; j <= SAMPLES; j++) {
						int sampleX = (int) (x + j * stepX);
						int sampleY = (int) (y + j * stepY);
						if ((uint) sampleX >= width || (uint) sampleY >= height)
							break;
						ColorBgra sample = data[sampleY * width + sampleX];
						float brightness = 0.114f * sample.B + 0.587f * sample.G + 0.299f * sample.R - threshold;
						if (brightness > 0)
							light += brightness * (1 - j / (float) (SAMPLES + 1));
					}

					destinationRow[i] = AddLight (sourceRow[i], strength * light * scale);
				}
			});
		}

		ColorBgra AddLight (ColorBgra original, float light)
		{
			float share = 1 - MathF.Exp (-light);
			float opacity = share * color.A;

			// This never exceeds the maximum value of a channel.
			float alpha = original.A + (255 - original.A) * opacity / 255;
			return ColorBgra.FromBgraClamped (
				Math.Min (alpha, original.B + (255 - original.B) * share * color.B / 255) + 0.5f,
				Math.Min (alpha, original.G + (255 - original.G) * share * color.G / 255) + 0.5f,
				Math.Min (alpha, original.R + (255 - original.R) * share * color.R / 255) + 0.5f,
				alpha + 0.5f);
		}
	}

	public enum RaySource
	{
		[Caption ("Bright Parts of the Image")]
		Image,

		[Caption ("Random Rays")]
		Random,
	}

	public sealed class LightRaysData : EffectData
	{
		[Caption ("Rays")]
		public RaySource Source { get; set; } = RaySource.Random;

		[Caption ("Light Source")]
		public CenterOffset<double> Center { get; set; }

		[Caption ("Strength")]
		[MinimumValue (0), MaximumValue (100)]
		public int Strength { get; set; } = 50;

		[Caption ("Length")]
		[MinimumValue (1), MaximumValue (100)]
		public int Length { get; set; } = 80;

		[Caption ("Color")]
		public Color Color { get; set; } = new (1, 0.95, 0.75);

		[Caption ("Number of Random Rays")]
		[MinimumValue (1), MaximumValue (100)]
		public int Rays { get; set; } = 24;

		[Caption ("Minimum Brightness of the Image")]
		[MinimumValue (0), MaximumValue (99)]
		public int Threshold { get; set; } = 60;

		[Caption ("Seed")]
		public RandomSeed Seed { get; set; } = new (0);
	}
}
