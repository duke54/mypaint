using System;
using System.Collections.Generic;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Draws many shapes at random positions.
/// </summary>
public sealed class RandomShapesEffect (IServiceProvider services) : OptionsEffect<RandomShapesEffect.RandomShapesData> (services)
{
	private readonly IPaletteService palette = services.GetService<IPaletteService> ();

	public override string Icon => Resources.Icons.EffectsRenderRandomShapes;

	public override string Name => Translations.GetString ("Random Shapes");

	public override string EffectMenuCategory => Translations.GetString ("Render");

	public override bool IsTileable => false;

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		Random random = new (Data.Seed.Value);
		int minimum = Math.Min (Data.MinimumSize, Data.MaximumSize);
		int maximum = Math.Max (Data.MinimumSize, Data.MaximumSize);

		CairoDrawing.Render (source, destination, area, Data.KeepImage, g => {
			for (int i = 0; i < Data.Count; i++) {

				PointD center = new (area.X + random.NextDouble () * area.Width, area.Y + random.NextDouble () * area.Height);
				double radius = (minimum + random.NextDouble () * (maximum - minimum)) / 2;
				double angle = random.NextDouble () * 2 * Math.PI;
				RandomShape shape = Data.Shape == RandomShape.Mixed ? (RandomShape) random.Next (1, (int) RandomShape.Line + 1) : Data.Shape;
				Color color = GetColor (random) with { A = Data.Opacity / 100d };

				g.NewPath ();
				switch (shape) {
					case RandomShape.Circle:
						g.Arc (center.X, center.Y, radius, 0, 2 * Math.PI);
						break;
					case RandomShape.Square:
						PolygonEffect.AppendPolygon (g, center, radius, 4, null, angle, 0);
						break;
					case RandomShape.Triangle:
						PolygonEffect.AppendPolygon (g, center, radius, 3, null, angle, 0);
						break;
					case RandomShape.Hexagon:
						PolygonEffect.AppendPolygon (g, center, radius, 6, null, angle, 0);
						break;
					case RandomShape.Star:
						PolygonEffect.AppendPolygon (g, center, radius, 5, 0.4, angle, 0);
						break;
					default:
						g.MoveTo (center.X - radius * Math.Cos (angle), center.Y - radius * Math.Sin (angle));
						g.LineTo (center.X + radius * Math.Cos (angle), center.Y + radius * Math.Sin (angle));
						break;
				}

				g.SetSourceColor (color);
				g.LineWidth = Math.Max (1, Data.LineWidth);
				if (Data.Fill && shape != RandomShape.Line)
					g.Fill ();
				else
					g.Stroke ();
			}
		});
	}

	private Color GetColor (Random random)
	{
		switch (Data.Colors) {
			case ShapeColors.Primary:
				return palette.PrimaryColor;
			case ShapeColors.PrimaryAndSecondary:
				return Color.Lerp (palette.PrimaryColor, palette.SecondaryColor, random.NextDouble ());
			case ShapeColors.Palette:
				IReadOnlyList<Color> colors = palette.CurrentPalette.Colors;
				return colors.Count > 0 ? colors[random.Next (colors.Count)] : palette.PrimaryColor;
			case ShapeColors.Pastel:
				return Color.FromHsv (random.NextDouble () * 360, 0.3 + 0.2 * random.NextDouble (), 0.9 + 0.1 * random.NextDouble ());
			default:
				return Color.FromHsv (random.NextDouble () * 360, 0.6 + 0.4 * random.NextDouble (), 0.5 + 0.5 * random.NextDouble ());
		}
	}

	public enum RandomShape
	{
		Mixed,
		Circle,
		Square,
		Triangle,
		Hexagon,
		Star,
		Line,
	}

	public enum ShapeColors
	{
		[Caption ("Random")]
		Random,

		[Caption ("Random Pastel Colors")]
		Pastel,

		[Caption ("Colors of the Palette")]
		Palette,

		[Caption ("Primary Color")]
		Primary,

		[Caption ("Between Primary and Secondary Color")]
		PrimaryAndSecondary,
	}

	public sealed class RandomShapesData : EffectData
	{
		[Caption ("Shape")]
		public RandomShape Shape { get; set; } = RandomShape.Mixed;

		[Caption ("Number of Shapes")]
		[MinimumValue (1), MaximumValue (2000)]
		public int Count { get; set; } = 60;

		[Caption ("Minimum Size")]
		[MinimumValue (1), MaximumValue (1000)]
		public int MinimumSize { get; set; } = 20;

		[Caption ("Maximum Size")]
		[MinimumValue (1), MaximumValue (1000)]
		public int MaximumSize { get; set; } = 120;

		[Caption ("Colors")]
		public ShapeColors Colors { get; set; } = ShapeColors.Random;

		[Caption ("Opacity")]
		[MinimumValue (1), MaximumValue (100)]
		public int Opacity { get; set; } = 70;

		[Caption ("Fill")]
		public bool Fill { get; set; } = true;

		[Caption ("Line Width")]
		[MinimumValue (1), MaximumValue (100)]
		public int LineWidth { get; set; } = 3;

		[Caption ("Draw on the Image")]
		public bool KeepImage { get; set; } = true;

		[Caption ("Seed")]
		public RandomSeed Seed { get; set; } = new (0);
	}
}
