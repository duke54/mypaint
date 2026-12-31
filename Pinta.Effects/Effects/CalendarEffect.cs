using System;
using System.Globalization;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Draws the calendar of a month in the selected area.
/// </summary>
public sealed class CalendarEffect (IServiceProvider services) : OptionsEffect<CalendarEffect.CalendarData> (services)
{
	public override string Icon => Resources.Icons.EffectsRenderCalendar;

	public override string Name => Translations.GetString ("Calendar");

	public override string EffectMenuCategory => Translations.GetString ("Render");

	public override bool IsTileable => false;

	private const int DAYS_PER_WEEK = 7;

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
		=> CairoDrawing.Render (source, destination, area, keepImage: true, g => Draw (g, area));

	private void Draw (Context g, RectangleI area)
	{
		DateTimeFormatInfo format = CultureInfo.CurrentCulture.DateTimeFormat;
		DateTime firstDay = new (Data.Year, (int) Data.Month + 1, 1);
		int days = DateTime.DaysInMonth (firstDay.Year, firstDay.Month);
		int start = ((int) firstDay.DayOfWeek - (int) Data.FirstDay + DAYS_PER_WEEK) % DAYS_PER_WEEK;
		int weeks = (start + days + DAYS_PER_WEEK - 1) / DAYS_PER_WEEK;

		// One row for the days of the week, and more space for the title
		const double TITLE_ROWS = 1.4;
		double rowHeight = area.Height / (weeks + 1 + (Data.ShowTitle ? TITLE_ROWS : 0));
		double columnWidth = area.Width / (double) DAYS_PER_WEEK;
		double top = area.Y + (Data.ShowTitle ? TITLE_ROWS * rowHeight : 0);
		double size = Math.Min (rowHeight * 0.5, columnWidth * 0.32) * Data.TextSize / 100;

		if (Data.Background.A > 0) {
			g.Rectangle (area.X, area.Y, area.Width, area.Height);
			g.SetSourceColor (Data.Background);
			g.Fill ();
		}

		if (Data.ShowTitle)
			DrawCentered (firstDay.ToString (format.YearMonthPattern, CultureInfo.CurrentCulture), new (area.X + area.Width / 2d, area.Y + TITLE_ROWS * rowHeight / 2), size * 1.5, Data.TextColor, isBold: true);

		for (int column = 0; column < DAYS_PER_WEEK; column++) {
			DayOfWeek day = (DayOfWeek) (((int) Data.FirstDay + column) % DAYS_PER_WEEK);
			DrawCentered (format.GetAbbreviatedDayName (day), new (area.X + (column + 0.5) * columnWidth, top + rowHeight / 2), size * 0.8, GetColor (day), isBold: true);
		}

		for (int i = 0; i < days; i++) {
			int column = (start + i) % DAYS_PER_WEEK;
			int row = (start + i) / DAYS_PER_WEEK + 1;
			DrawCentered (
				(i + 1).ToString (CultureInfo.CurrentCulture),
				new (area.X + (column + 0.5) * columnWidth, top + (row + 0.5) * rowHeight),
				size,
				GetColor (firstDay.AddDays (i).DayOfWeek),
				isBold: false);
		}

		if (Data.ShowGrid) {
			double lineWidth = Math.Max (1, Math.Round (size / 20));
			g.LineWidth = lineWidth;
			g.SetSourceColor (Data.TextColor with { A = Data.TextColor.A * 0.5 });
			for (int row = 1; row <= weeks + 1; row++) {
				double y = Math.Min (area.Bottom + 1 - lineWidth / 2, Math.Round (top + row * rowHeight) + lineWidth / 2);
				g.MoveTo (area.X, y);
				g.LineTo (area.Right + 1, y);
			}
			for (int column = 0; column <= DAYS_PER_WEEK; column++) {
				double x = Math.Clamp (Math.Round (area.X + column * columnWidth) + lineWidth / 2, area.X + lineWidth / 2, area.Right + 1 - lineWidth / 2);
				g.MoveTo (x, top + rowHeight);
				g.LineTo (x, area.Bottom + 1);
			}
			g.Stroke ();
		}

		Color GetColor (DayOfWeek day)
			=> day is DayOfWeek.Saturday or DayOfWeek.Sunday ? Data.WeekendColor : Data.TextColor;

		void DrawCentered (string text, PointD center, double fontSize, Color color, bool isBold)
		{
			using Pango.Layout layout = CairoDrawing.CreateLayout (g, text, Data.Font, fontSize, isBold);
			CairoDrawing.DrawText (g, layout, center, new (0.5, 0.5), color);
		}
	}

	// The names are translated with the names of the months in the user interface.
	public enum CalendarMonth
	{
		January,
		February,
		March,
		April,
		May,
		June,
		July,
		August,
		September,
		October,
		November,
		December,
	}

	public sealed class CalendarData : EffectData
	{
		[Caption ("Month")]
		public CalendarMonth Month { get; set; } = (CalendarMonth) (DateTime.Today.Month - 1);

		[Caption ("Year")]
		[MinimumValue (1900), MaximumValue (2200)]
		public int Year { get; set; } = DateTime.Today.Year;

		[Caption ("First Day of the Week")]
		public DayOfWeek FirstDay { get; set; } = CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;

		[Caption ("Font")]
		[FontName]
		public string Font { get; set; } = "Sans";

		[Caption ("Text Size (Percent)")]
		[MinimumValue (20), MaximumValue (200)]
		public int TextSize { get; set; } = 100;

		[Caption ("Text Color")]
		public Color TextColor { get; set; } = Color.Black;

		[Caption ("Color of the Weekend")]
		public Color WeekendColor { get; set; } = new (0.8, 0.15, 0.15);

		[Caption ("Background Color")]
		public Color Background { get; set; } = new (1, 1, 1, 0.8);

		[Caption ("Show Month and Year")]
		public bool ShowTitle { get; set; } = true;

		[Caption ("Draw Lines Between the Days")]
		public bool ShowGrid { get; set; } = true;
	}
}
