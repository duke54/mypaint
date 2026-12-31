using System;
using System.Collections.Generic;
using System.Globalization;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Writes a text along a circle, a spiral, a wave or a slanted line.
/// </summary>
public sealed class ShapedTextEffect (IServiceProvider services) : OptionsEffect<ShapedTextEffect.ShapedTextData> (services)
{
	public override string Icon => Resources.Icons.EffectsTextShaped;

	public override string Name => Translations.GetString ("Shaped Text");

	public override string EffectMenuCategory => Translations.GetString ("Text Formations");

	public override bool IsTileable => false;

	/// <param name="Position">The position on the base line</param>
	/// <param name="Angle">The direction of the base line in radians</param>
	private readonly record struct PathPoint (PointD Position, double Angle);

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		CairoDrawing.Render (source, destination, area, Data.KeepImage, g => {

			string text = Data.Text.ReplaceLineEndings (" ");
			if (string.IsNullOrWhiteSpace (text))
				return;

			PointD center = new (
				area.X + area.Width * (1 + Data.Center.Horizontal) / 2,
				area.Y + area.Height * (1 + Data.Center.Vertical) / 2);

			// The positions of the characters are taken from the whole text, so that their distances are correct.
			using Pango.Layout whole = CairoDrawing.CreateLayout (g, text, Data.Font, Data.Size, Data.Bold, Data.Italic);
			whole.GetPixelSize (out int logicalWidth, out _);
			double length = logicalWidth + Data.Spacing * (new StringInfo (text).LengthInTextElements - 1);
			Func<double, PathPoint> getPoint = CreatePath (center, length);

			g.SetSourceColor (Data.Color);

			int index = 0;
			int number = 0;
			foreach (string character in GetCharacters (text)) {

				whole.IndexToPos (index, out RectangleI position);
				index += System.Text.Encoding.UTF8.GetByteCount (character);
				double width = Pango.Functions.UnitsToDouble (Math.Abs (position.Width));
				double left = Pango.Functions.UnitsToDouble (Math.Min (position.X, position.X + position.Width));
				PathPoint point = getPoint (left + width / 2 + number * Data.Spacing);
				number++;

				using Pango.Layout layout = CairoDrawing.CreateLayout (g, character, Data.Font, Data.Size, Data.Bold, Data.Italic);
				double baseline = Pango.Functions.UnitsToDouble (layout.GetBaseline ());

				g.Save ();
				g.Translate (point.Position.X, point.Position.Y);
				g.Rotate (point.Angle);
				g.MoveTo (-width / 2, -baseline);
				PangoCairo.Functions.ShowLayout (g, layout);
				g.Restore ();
			}
		});
	}

	private static IEnumerable<string> GetCharacters (string text)
	{
		TextElementEnumerator elements = StringInfo.GetTextElementEnumerator (text);
		while (elements.MoveNext ())
			yield return elements.GetTextElement ();
	}

	/// <summary>
	/// Returns the position for each distance from the beginning of the text.
	/// </summary>
	private Func<double, PathPoint> CreatePath (PointD center, double length)
	{
		double start = Data.Angle.ToRadians ().Radians;
		double radius = Data.Radius;
		(double sin, double cos) = Math.SinCos (-start);

		switch (Data.Shape) {

			case TextShape.Circle:
				// The middle of the text is at the top, or at the bottom if it is written on the inner side.
				return distance => {
					double turn = (distance - length / 2) / radius;
					if (Data.Inside) {
						double direction = Math.PI / 2 - turn - start;
						return new (GetCirclePoint (direction, radius), direction - Math.PI / 2);
					} else {
						double direction = -Math.PI / 2 + turn - start;
						return new (GetCirclePoint (direction, radius), direction + Math.PI / 2);
					}
				};

			case TextShape.Spiral:
				// The radius gets smaller with each turn. The length of the path is approximated in small steps.
				double spacing = Data.Size * 1.4;
				return distance => {
					double direction = -Math.PI / 2 - start;
					double current = radius;
					const double STEP = 0.5;
					for (double walked = 0; walked < distance; walked += STEP) {
						double turn = STEP / Math.Max (current, 1);
						direction += turn;
						current = Math.Max (0, current - spacing * turn / (2 * Math.PI));
					}
					return new (GetCirclePoint (direction, current), direction + Math.PI / 2);
				};

			case TextShape.Wave:
				double waveLength = Math.Max (1, 4 * radius);
				return distance => {
					double x = distance - length / 2;
					double phase = 2 * Math.PI * x / waveLength;
					double height = -Data.WaveHeight * Math.Sin (phase);
					double slope = -Data.WaveHeight * Math.Cos (phase) * 2 * Math.PI / waveLength;
					return new (Rotate (x, height), Math.Atan (slope) - start);
				};

			default:
				// Each character stays upright.
				return distance => new (Rotate (distance - length / 2, 0), Data.Upright ? 0 : -start);
		}

		PointD GetCirclePoint (double direction, double distance)
			=> new (center.X + distance * Math.Cos (direction), center.Y + distance * Math.Sin (direction));

		PointD Rotate (double x, double y)
			=> new (center.X + x * cos - y * sin, center.Y + x * sin + y * cos);
	}

	public enum TextShape
	{
		Circle,
		Spiral,
		Wave,

		[Caption ("Slanted Line")]
		Line,
	}

	public sealed class ShapedTextData : EffectData
	{
		[Caption ("Text")]
		[MultiLine]
		public string Text { get; set; } = "Text in a circle";

		[Caption ("Shape")]
		public TextShape Shape { get; set; } = TextShape.Circle;

		[Caption ("Font")]
		[FontName]
		public string Font { get; set; } = "Sans";

		[Caption ("Size")]
		[MinimumValue (5), MaximumValue (500)]
		public int Size { get; set; } = 40;

		[Caption ("Bold")]
		public bool Bold { get; set; } = false;

		[Caption ("Italic")]
		public bool Italic { get; set; } = false;

		[Caption ("Color")]
		public Color Color { get; set; } = Color.Black;

		[Caption ("Center")]
		public CenterOffset<double> Center { get; set; }

		[Caption ("Radius")]
		[Hint ("For waves, this is a quarter of the wave length.")]
		[MinimumValue (5), MaximumValue (2000)]
		public int Radius { get; set; } = 120;

		[Caption ("Wave Height")]
		[MinimumValue (0), MaximumValue (500)]
		public int WaveHeight { get; set; } = 30;

		[Caption ("Angle")]
		public DegreesAngle Angle { get; set; } = new (0);

		[Caption ("Additional Distance Between the Characters")]
		[MinimumValue (-50), MaximumValue (200)]
		public int Spacing { get; set; } = 0;

		[Caption ("Write on the Inner Side of the Circle")]
		public bool Inside { get; set; } = false;

		[Caption ("Keep the Characters of a Slanted Line Upright")]
		public bool Upright { get; set; } = false;

		[Caption ("Draw on the Image")]
		public bool KeepImage { get; set; } = true;
	}
}
