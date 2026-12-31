using System;
using System.Globalization;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Draws lines with arrows that show the width and the height of the selected area.
/// </summary>
public sealed class DimensionsEffect (IServiceProvider services) : OptionsEffect<DimensionsEffect.DimensionsData> (services)
{
	public override string Icon => Resources.Icons.EffectsRenderDimensions;

	public override string Name => Translations.GetString ("Dimensions");

	public override string EffectMenuCategory => Translations.GetString ("Render");

	public override bool IsTileable => false;

	/// <summary>
	/// This is read before the effect is drawn by another thread.
	/// </summary>
	private ImageResolution resolution = ImageResolution.Default;

	public override Task<bool> Prepare (bool configure)
	{
		resolution = Workspace.ActiveDocument.Resolution;
		return Task.FromResult (true);
	}

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		CairoDrawing.Render (source, destination, area, keepImage: true, g => {

			// There is enough space for the text next to the line.
			double margin = Data.TextSize * 0.9 + Data.LineWidth;
			double left = area.X;
			double top = area.Y;
			double right = area.Right + 1;
			double bottom = area.Bottom + 1;

			if (Data.ShowWidth) {
				double y = Data.Position is DimensionPosition.TopLeft or DimensionPosition.TopRight ? top + margin : bottom - margin;
				DrawDimension (g, new (left, y), new (right, y), FormatLength (area.Width));
			}

			if (Data.ShowHeight) {
				double x = Data.Position is DimensionPosition.TopLeft or DimensionPosition.BottomLeft ? left + margin : right - margin;
				DrawDimension (g, new (x, bottom), new (x, top), FormatLength (area.Height));
			}
		});
	}

	private string FormatLength (int pixels)
	{
		string format = "0." + new string ('0', Data.Decimals);
		(double value, string unit) = Data.Unit switch {
			DimensionUnit.Inch => (pixels / resolution.GetPixelsPer (LengthUnit.Inch), "in"),
			DimensionUnit.Centimeter => (pixels / resolution.GetPixelsPer (LengthUnit.Centimeter), "cm"),
			DimensionUnit.Millimeter => (pixels / resolution.GetPixelsPer (LengthUnit.Centimeter) * 10, "mm"),
			_ => (pixels, "px"),
		};

		value *= Data.Scale;
		bool isWhole = Data.Unit == DimensionUnit.Pixel && Data.Scale == 1;
		return $"{value.ToString (isWhole || Data.Decimals == 0 ? "0" : format, CultureInfo.CurrentCulture)} {unit}";
	}

	private void DrawDimension (Context g, PointD start, PointD end, string text)
	{
		double lineWidth = Data.LineWidth;
		double length = start.Distance (end);
		double arrowLength = Math.Min (length / 3, 4 * lineWidth + 6);
		double arrowWidth = arrowLength * 0.35;

		using Pango.Layout layout = CairoDrawing.CreateLayout (g, text, Data.Font, Data.TextSize);
		layout.GetPixelSize (out int textWidth, out int textHeight);

		g.Save ();
		g.Translate (start.X, start.Y);
		g.Rotate (Math.Atan2 (end.Y - start.Y, end.X - start.X));
		g.SetSourceColor (Data.Color);
		g.LineWidth = lineWidth;

		// The line has a gap for the text, if there is enough space for it.
		double gap = textWidth + textHeight * 0.5;
		bool hasGap = length > gap + 3 * arrowLength;
		g.MoveTo (arrowLength / 2, 0);
		if (hasGap) {
			g.LineTo ((length - gap) / 2, 0);
			g.MoveTo ((length + gap) / 2, 0);
		}
		g.LineTo (length - arrowLength / 2, 0);

		// The end marks are inside of the area.
		g.MoveTo (lineWidth / 2, -arrowWidth * 1.8);
		g.LineTo (lineWidth / 2, arrowWidth * 1.8);
		g.MoveTo (length - lineWidth / 2, -arrowWidth * 1.8);
		g.LineTo (length - lineWidth / 2, arrowWidth * 1.8);
		g.Stroke ();

		AppendArrow (0, 1);
		AppendArrow (length, -1);
		g.Fill ();

		// Otherwise, the text is next to the line.
		CairoDrawing.DrawText (g, layout, new (length / 2, hasGap ? 0 : lineWidth), new (0.5, hasGap ? 0.5 : 0), Data.Color);
		g.Restore ();

		void AppendArrow (double x, int direction)
		{
			g.MoveTo (x, 0);
			g.LineTo (x + direction * arrowLength, -arrowWidth);
			g.LineTo (x + direction * arrowLength, arrowWidth);
			g.ClosePath ();
		}
	}

	public enum DimensionUnit
	{
		[Caption ("Pixels")]
		Pixel,

		[Caption ("Inches")]
		Inch,

		[Caption ("Centimeters")]
		Centimeter,

		[Caption ("Millimeters")]
		Millimeter,
	}

	public enum DimensionPosition
	{
		[Caption ("Top and Left")]
		TopLeft,

		[Caption ("Top and Right")]
		TopRight,

		[Caption ("Bottom and Left")]
		BottomLeft,

		[Caption ("Bottom and Right")]
		BottomRight,
	}

	public sealed class DimensionsData : EffectData
	{
		[Caption ("Show Width")]
		public bool ShowWidth { get; set; } = true;

		[Caption ("Show Height")]
		public bool ShowHeight { get; set; } = true;

		[Caption ("Position")]
		public DimensionPosition Position { get; set; } = DimensionPosition.TopLeft;

		[Caption ("Unit")]
		public DimensionUnit Unit { get; set; } = DimensionUnit.Pixel;

		[Caption ("Scale Factor")]
		[Hint ("Each length is multiplied by this value, for example for the scale of a plan.")]
		[MinimumValue (0), MaximumValue (1000)]
		public double Scale { get; set; } = 1;

		[Caption ("Decimal Places")]
		[MinimumValue (0), MaximumValue (4)]
		public int Decimals { get; set; } = 2;

		[Caption ("Color")]
		public Color Color { get; set; } = Color.Black;

		[Caption ("Line Width")]
		[MinimumValue (1), MaximumValue (20)]
		public int LineWidth { get; set; } = 1;

		[Caption ("Font")]
		[FontName]
		public string Font { get; set; } = "Sans";

		[Caption ("Text Size")]
		[MinimumValue (5), MaximumValue (200)]
		public int TextSize { get; set; } = 16;
	}
}
