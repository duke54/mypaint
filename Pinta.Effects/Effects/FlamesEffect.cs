using System;
using System.Collections.Immutable;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Draws flames that burn at the lower edge of the image.
/// </summary>
public sealed class FlamesEffect (IServiceProvider services) : OptionsEffect<FlamesEffect.FlamesData> (services)
{
	private readonly ILivePreview live_preview = services.GetService<ILivePreview> ();

	public override string Icon => Resources.Icons.EffectsRenderFlames;

	public override string Name => Translations.GetString ("Flames");

	public override string EffectMenuCategory => Translations.GetString ("Render");

	private sealed record ColorTable (ImmutableArray<ColorBgra> Colors);

	/// <summary>
	/// Returns the color for each temperature, with premultiplied alpha.
	/// </summary>
	private ColorTable CreateTable ()
	{
		Color outer = Data.OuterColor;
		Color inner = Data.InnerColor;
		var result = ImmutableArray.CreateBuilder<ColorBgra> (256);

		for (int i = 0; i < 256; i++) {
			double heat = i / 255d;
			Color color = heat < 0.6
				? Color.Lerp (outer, inner, heat / 0.6)
				: Color.Lerp (inner, new Color (1, 1, 0.9), (heat - 0.6) / 0.4 * 0.8);
			double opacity = Math.Clamp (heat * 2.2, 0, 1);
			result.Add ((color with { A = color.A * opacity }).ToColorBgra ());
		}

		return new (result.MoveToImmutable ());
	}

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		ImmutableArray<ColorBgra> table = GetRenderData (CreateTable).Colors;
		RectangleI bounds = live_preview.RenderBounds;
		double flameHeight = Math.Max (1, bounds.Height * Data.Height / 100d);
		double scale = 1 / (double) Data.Size;
		double turbulence = Data.Turbulence / 100d;
		byte seed = (byte) (Data.Seed.Value % 251);
		double movement = Data.Seed.Value % 9973;

		PixelRows.Render (source, destination, area, 1, (y, sourceRow, destinationRow) => {

			// 0 at the lower edge, and 1 at the top of the flames
			double level = (bounds.Bottom + 1 - y) / flameHeight;

			for (int i = 0; i < sourceRow.Length; i++) {

				int x = area.Left + i - bounds.Left;

				// The flames are long and narrow, and their edges are moved to the side by a second noise.
				double sway = PerlinNoise.Compute (new PointD (x * scale * 0.7, y * scale * 0.5 + movement), 2, 0.5, seed) * turbulence;
				double noise = PerlinNoise.Compute (new PointD (x * scale + sway * 2.5, y * scale * 0.35 + movement), 4, 0.5, seed);

				double heat = 0.95 - level + noise * (0.5 + 0.7 * level) * 1.3;
				int index = (int) Math.Clamp (255 * heat, 0, 255);

				ColorBgra background = Data.KeepImage ? sourceRow[i] : ColorBgra.Transparent;
				destinationRow[i] = level > 1.6 ? background : table[index].DrawnOn (background);
			}
		});
	}

	public sealed class FlamesData : EffectData
	{
		[Caption ("Height")]
		[MinimumValue (5), MaximumValue (150)]
		public int Height { get; set; } = 70;

		[Caption ("Width of a Flame")]
		[MinimumValue (5), MaximumValue (300)]
		public int Size { get; set; } = 50;

		[Caption ("Turbulence")]
		[MinimumValue (0), MaximumValue (100)]
		public int Turbulence { get; set; } = 50;

		[Caption ("Outer Color")]
		public Color OuterColor { get; set; } = new (0.8, 0.08, 0);

		[Caption ("Inner Color")]
		public Color InnerColor { get; set; } = new (1, 0.75, 0.1);

		[Caption ("Draw on the Image")]
		public bool KeepImage { get; set; } = true;

		[Caption ("Seed")]
		public RandomSeed Seed { get; set; } = new (0);
	}
}
