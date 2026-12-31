using System;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Draws a chart of some values in the selected area.
/// </summary>
public sealed class ChartEffect (IServiceProvider services) : OptionsEffect<ChartEffect.ChartData> (services)
{
	public override string Icon => Resources.Icons.EffectsRenderChart;

	public override string Name => Translations.GetString ("Chart / Graph");

	public override string EffectMenuCategory => Translations.GetString ("Render");

	public override bool IsTileable => false;

	internal readonly record struct Entry (string Label, double Value);

	/// <summary>
	/// Reads one value from each line. The label is in front of the last separator.
	/// </summary>
	internal static ImmutableArray<Entry> ParseEntries (string text)
	{
		var result = ImmutableArray.CreateBuilder<Entry> ();

		foreach (string line in text.Split ('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)) {

			int separator = line.LastIndexOfAny ([':', ';', '\t', '=']);
			string label = separator < 0 ? string.Empty : line[..separator].Trim ();
			string number = line[(separator + 1)..].Trim ();

			// Both notations are accepted, because values are often copied from other applications.
			if (double.TryParse (number, NumberStyles.Float, CultureInfo.CurrentCulture, out double value)
				|| double.TryParse (number, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
				result.Add (new (label, value));
		}

		return result.ToImmutable ();
	}

	/// <summary>
	/// The colors were chosen so that neighbors are distinguishable with all common types of color blindness.
	/// </summary>
	private static readonly ImmutableArray<Color> series_colors = [
		new (0.26, 0.47, 0.76),
		new (0.93, 0.56, 0.2),
		new (0.33, 0.63, 0.49),
		new (0.82, 0.33, 0.38),
		new (0.55, 0.45, 0.72),
		new (0.89, 0.76, 0.27),
		new (0.4, 0.7, 0.82),
		new (0.55, 0.42, 0.34),
	];

	private Color GetColor (int index)
		=> Data.UseOneColor ? Data.Color : series_colors[index % series_colors.Length];

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		ImmutableArray<Entry> entries = ParseEntries (Data.Values);

		CairoDrawing.Render (source, destination, area, keepImage: true, g => {

			g.Rectangle (area.X, area.Y, area.Width, area.Height);
			g.SetSourceColor (Data.Background);
			g.Fill ();

			double margin = Data.TextSize;
			RectangleD content = new (area.X + margin, area.Y + margin, Math.Max (1, area.Width - 2 * margin), Math.Max (1, area.Height - 2 * margin));

			if (!string.IsNullOrWhiteSpace (Data.Title)) {
				using Pango.Layout title = CairoDrawing.CreateLayout (g, Data.Title.Trim (), Data.Font, Data.TextSize * 1.4, isBold: true);
				title.GetPixelSize (out _, out int height);
				CairoDrawing.DrawText (g, title, new (content.X + content.Width / 2, content.Y), new (0.5, 0), Data.TextColor);
				double used = height + margin / 2;
				content = content with { Y = content.Y + used, Height = Math.Max (1, content.Height - used) };
			}

			if (entries.IsEmpty)
				return;

			switch (Data.Type) {
				case ChartType.Pie:
				case ChartType.Donut:
					DrawPie (g, content, entries);
					break;
				case ChartType.HorizontalBars:
					DrawHorizontalBars (g, content, entries);
					break;
				default:
					DrawColumns (g, content, entries);
					break;
			}
		});
	}

	private static string FormatValue (double value)
		=> value.ToString ("0.##", CultureInfo.CurrentCulture);

	/// <summary>
	/// Returns a round distance between two lines of the grid.
	/// </summary>
	internal static double GetGridStep (double range, int maxLines)
	{
		double minimum = range / maxLines;
		double power = Math.Pow (10, Math.Floor (Math.Log10 (minimum)));
		double[] factors = [1, 2, 2.5, 5, 10];
		return factors.First (factor => factor * power >= minimum * 0.999999) * power;
	}

	/// <summary>
	/// Returns the values at both ends of the axis, which always contains 0.
	/// </summary>
	private static (double Lowest, double Highest, double Step) GetScale (ImmutableArray<Entry> entries, int maxLines)
	{
		double lowest = Math.Min (0, entries.Min (entry => entry.Value));
		double highest = Math.Max (0, entries.Max (entry => entry.Value));
		if (lowest == highest)
			highest = 1;

		double step = GetGridStep (highest - lowest, maxLines);
		return (Math.Floor (lowest / step + 1e-9) * step, Math.Ceiling (highest / step - 1e-9) * step, step);
	}

	private void DrawColumns (Context g, RectangleD area, ImmutableArray<Entry> entries)
	{
		double textSize = Data.TextSize;
		(double lowest, double highest, double step) = GetScale (entries, Math.Max (2, (int) (area.Height / (textSize * 3))));

		double labelHeight = entries.Any (entry => entry.Label.Length > 0) ? textSize * 1.6 : textSize * 0.5;
		double valueHeight = Data.ShowValues ? textSize * 1.4 : textSize * 0.4;
		double axisWidth = 0;
		for (double value = lowest; value <= highest + step / 2; value += step) {
			using Pango.Layout layout = CairoDrawing.CreateLayout (g, FormatValue (value), Data.Font, textSize);
			layout.GetPixelSize (out int width, out _);
			axisWidth = Math.Max (axisWidth, width + textSize * 0.5);
		}

		RectangleD plot = new (area.X + axisWidth, area.Y + valueHeight, Math.Max (1, area.Width - axisWidth), Math.Max (1, area.Height - labelHeight - valueHeight));

		for (double value = lowest; value <= highest + step / 2; value += step) {
			double y = GetY (value);
			DrawGridLine (g, new (plot.X, y), new (plot.X + plot.Width, y), isAxis: Math.Abs (value) < step / 2);
			using Pango.Layout layout = CairoDrawing.CreateLayout (g, FormatValue (value), Data.Font, textSize);
			CairoDrawing.DrawText (g, layout, new (plot.X - textSize * 0.5, y), new (1, 0.5), Data.TextColor);
		}

		double columnWidth = plot.Width / entries.Length;

		if (Data.Type is ChartType.Line or ChartType.Area) {

			g.NewPath ();
			for (int i = 0; i < entries.Length; i++)
				g.LineTo (GetX (i), GetY (entries[i].Value));

			if (Data.Type == ChartType.Area) {
				g.LineTo (GetX (entries.Length - 1), GetY (0));
				g.LineTo (GetX (0), GetY (0));
				g.ClosePath ();
				g.SetSourceColor (Data.Color with { A = Data.Color.A * 0.45 });
				g.Fill ();
				for (int i = 0; i < entries.Length; i++)
					g.LineTo (GetX (i), GetY (entries[i].Value));
			}

			g.LineWidth = Math.Max (2, textSize / 6);
			g.LineJoin = LineJoin.Round;
			g.SetSourceColor (Data.Color);
			g.Stroke ();

			for (int i = 0; i < entries.Length; i++) {
				g.Arc (GetX (i), GetY (entries[i].Value), g.LineWidth * 1.6, 0, 2 * Math.PI);
				g.Fill ();
			}

		} else {
			for (int i = 0; i < entries.Length; i++) {
				double top = GetY (Math.Max (0, entries[i].Value));
				double bottom = GetY (Math.Min (0, entries[i].Value));
				g.Rectangle (plot.X + (i + 0.15) * columnWidth, top, columnWidth * 0.7, bottom - top);
				g.SetSourceColor (GetColor (i));
				g.Fill ();
			}
		}

		for (int i = 0; i < entries.Length; i++) {

			if (entries[i].Label.Length > 0) {
				using Pango.Layout label = CreateLabel (g, entries[i].Label, columnWidth);
				CairoDrawing.DrawText (g, label, new (GetX (i), plot.Y + plot.Height + textSize * 0.3), new (0.5, 0), Data.TextColor);
			}

			if (Data.ShowValues) {
				using Pango.Layout value = CairoDrawing.CreateLayout (g, FormatValue (entries[i].Value), Data.Font, textSize * 0.9);
				bool isAbove = entries[i].Value >= 0;
				CairoDrawing.DrawText (g, value, new (GetX (i), GetY (entries[i].Value) + (isAbove ? -1 : 1) * textSize * 0.4), new (0.5, isAbove ? 1 : 0), Data.TextColor);
			}
		}

		double GetX (int index) => plot.X + (index + 0.5) * columnWidth;
		double GetY (double value) => plot.Y + plot.Height * (highest - value) / (highest - lowest);
	}

	/// <summary>
	/// Creates a label that is cut off if it is too long.
	/// </summary>
	private Pango.Layout CreateLabel (Context g, string text, double maxWidth)
	{
		Pango.Layout result = CairoDrawing.CreateLayout (g, text, Data.Font, Data.TextSize);
		result.GetPixelSize (out int width, out _);
		if (width > maxWidth) {
			result.SetEllipsize (Pango.EllipsizeMode.End);
			result.SetWidth (Pango.Functions.UnitsFromDouble (maxWidth));
		}
		return result;
	}

	private void DrawHorizontalBars (Context g, RectangleD area, ImmutableArray<Entry> entries)
	{
		double textSize = Data.TextSize;
		(double lowest, double highest, double step) = GetScale (entries, Math.Max (2, (int) (area.Width / (textSize * 6))));

		double labelWidth = 0;
		foreach (Entry entry in entries) {
			using Pango.Layout layout = CreateLabel (g, entry.Label, area.Width / 3);
			layout.GetPixelSize (out int width, out _);
			labelWidth = Math.Max (labelWidth, width + textSize * 0.5);
		}

		double valueWidth = Data.ShowValues ? textSize * 3 : textSize;
		RectangleD plot = new (area.X + labelWidth, area.Y, Math.Max (1, area.Width - labelWidth - valueWidth), Math.Max (1, area.Height - textSize * 1.6));

		for (double value = lowest; value <= highest + step / 2; value += step) {
			double x = GetX (value);
			DrawGridLine (g, new (x, plot.Y), new (x, plot.Y + plot.Height), isAxis: Math.Abs (value) < step / 2);
			using Pango.Layout layout = CairoDrawing.CreateLayout (g, FormatValue (value), Data.Font, textSize);
			CairoDrawing.DrawText (g, layout, new (x, plot.Y + plot.Height + textSize * 0.3), new (0.5, 0), Data.TextColor);
		}

		double rowHeight = plot.Height / entries.Length;
		for (int i = 0; i < entries.Length; i++) {

			double left = GetX (Math.Min (0, entries[i].Value));
			double right = GetX (Math.Max (0, entries[i].Value));
			double middle = plot.Y + (i + 0.5) * rowHeight;

			g.Rectangle (left, middle - rowHeight * 0.35, right - left, rowHeight * 0.7);
			g.SetSourceColor (GetColor (i));
			g.Fill ();

			using Pango.Layout label = CreateLabel (g, entries[i].Label, area.Width / 3);
			CairoDrawing.DrawText (g, label, new (plot.X - textSize * 0.5, middle), new (1, 0.5), Data.TextColor);

			if (Data.ShowValues) {
				using Pango.Layout value = CairoDrawing.CreateLayout (g, FormatValue (entries[i].Value), Data.Font, textSize * 0.9);
				CairoDrawing.DrawText (g, value, new (right + textSize * 0.3, middle), new (0, 0.5), Data.TextColor);
			}
		}

		double GetX (double value) => plot.X + plot.Width * (value - lowest) / (highest - lowest);
	}

	private void DrawGridLine (Context g, PointD start, PointD end, bool isAxis)
	{
		g.LineWidth = 1;
		g.SetSourceColor (Data.TextColor with { A = Data.TextColor.A * (isAxis ? 0.8 : 0.2) });
		g.MoveTo (Math.Round (start.X) + 0.5, Math.Round (start.Y) + 0.5);
		g.LineTo (Math.Round (end.X) + 0.5, Math.Round (end.Y) + 0.5);
		g.Stroke ();
	}

	private void DrawPie (Context g, RectangleD area, ImmutableArray<Entry> entries)
	{
		double textSize = Data.TextSize;
		double sum = entries.Sum (entry => Math.Max (0, entry.Value));
		if (sum <= 0)
			return;

		double legendWidth = Math.Min (area.Width * 0.45, textSize * 14);
		double radius = Math.Max (1, Math.Min (area.Width - legendWidth, area.Height) / 2);
		PointD center = new (area.X + radius, area.Y + area.Height / 2);
		double innerRadius = Data.Type == ChartType.Donut ? radius * 0.55 : 0;
		double angle = -Math.PI / 2;
		double lineHeight = textSize * 1.6;
		double legendTop = center.Y - (entries.Length - 1) * lineHeight / 2;

		for (int i = 0; i < entries.Length; i++) {

			double share = Math.Max (0, entries[i].Value) / sum;
			double end = angle + share * 2 * Math.PI;

			// All parts must be distinguishable, so they always have different colors.
			Color color = series_colors[i % series_colors.Length];

			if (share > 0) {
				g.NewPath ();
				if (innerRadius > 0)
					g.ArcNegative (center.X, center.Y, innerRadius, end, angle);
				else if (share < 1)
					g.MoveTo (center.X, center.Y);
				g.Arc (center.X, center.Y, radius, angle, end);
				g.ClosePath ();
				g.SetSourceColor (color);
				g.FillPreserve ();
				g.LineWidth = Math.Max (1, textSize / 8);
				g.SetSourceColor (Data.Background with { A = 1 });
				if (share < 1)
					g.StrokePreserve ();
				g.NewPath ();
			}

			angle = end;

			double y = legendTop + i * lineHeight;
			double x = center.X + radius + textSize * 1.5;
			g.Rectangle (x, y - textSize / 2, textSize, textSize);
			g.SetSourceColor (color);
			g.Fill ();

			string text = Data.ShowValues ? $"{entries[i].Label} ({share.ToString ("P0", CultureInfo.CurrentCulture)})" : entries[i].Label;
			using Pango.Layout label = CreateLabel (g, text.Trim (), Math.Max (1, area.X + area.Width - x - textSize * 1.5));
			CairoDrawing.DrawText (g, label, new (x + textSize * 1.5, y), new (0, 0.5), Data.TextColor);
		}
	}

	public enum ChartType
	{
		Columns,

		[Caption ("Horizontal Bars")]
		HorizontalBars,

		Line,
		Area,
		Pie,
		Donut,
	}

	public sealed class ChartData : EffectData
	{
		[Caption ("Type")]
		public ChartType Type { get; set; } = ChartType.Columns;

		[Caption ("Values")]
		[Hint ("One value in each line, optionally with a label in front of it, for example \"March: 12.5\".")]
		[MultiLine]
		public string Values { get; set; } = "A: 12\nB: 19\nC: 7\nD: 15";

		[Caption ("Title")]
		public string Title { get; set; } = string.Empty;

		[Caption ("Show Values")]
		public bool ShowValues { get; set; } = true;

		[Caption ("Font")]
		[FontName]
		public string Font { get; set; } = "Sans";

		[Caption ("Text Size")]
		[MinimumValue (6), MaximumValue (100)]
		public int TextSize { get; set; } = 16;

		[Caption ("Text Color")]
		public Color TextColor { get; set; } = new (0.15, 0.15, 0.15);

		[Caption ("Use One Color for All Bars")]
		public bool UseOneColor { get; set; } = false;

		[Caption ("Color")]
		public Color Color { get; set; } = new (0.26, 0.47, 0.76);

		[Caption ("Background Color")]
		public Color Background { get; set; } = Color.White;
	}
}
