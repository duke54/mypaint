using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Draws a regular polygon or a star.
/// </summary>
public sealed class PolygonEffect (IServiceProvider services) : OptionsEffect<PolygonEffect.PolygonData> (services)
{
	public override string Icon => Resources.Icons.EffectsRenderPolygon;

	public override string Name => Translations.GetString ("Polygon / Star");

	public override string EffectMenuCategory => Translations.GetString ("Render");

	public override bool IsTileable => false;

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		CairoDrawing.Render (source, destination, area, Data.KeepImage, g => {

			double radius = Math.Min (area.Width, area.Height) / 2d * Data.Size / 100;
			PointD center = new (
				area.X + area.Width * (1 + Data.Center.Horizontal) / 2,
				area.Y + area.Height * (1 + Data.Center.Vertical) / 2);

			AppendPolygon (g, center, radius, Data.Corners, Data.IsStar ? Data.InnerRadius / 100d : null, Data.Angle.ToRadians ().Radians, Data.Roundness / 100d);

			g.LineJoin = Data.Roundness > 0 ? LineJoin.Round : LineJoin.Miter;
			g.LineWidth = Data.LineWidth;

			if (Data.Fill) {
				g.SetSourceColor (Data.FillColor);
				g.FillPreserve ();
			}

			if (Data.LineWidth > 0) {
				g.SetSourceColor (Data.LineColor);
				g.StrokePreserve ();
			}

			g.NewPath ();
		});
	}

	/// <param name="innerRadius">The distance of the inner corners of a star, as a fraction of the radius</param>
	/// <param name="angle">Without a rotation, the first corner is at the top.</param>
	/// <param name="roundness">0 for sharp corners, and 1 for the largest possible curves</param>
	internal static void AppendPolygon (Context g, PointD center, double radius, int corners, double? innerRadius, double angle, double roundness)
	{
		int count = innerRadius is null ? corners : 2 * corners;
		PointD[] points = new PointD[count];

		for (int i = 0; i < count; i++) {
			double distance = innerRadius is double inner && i % 2 == 1 ? radius * inner : radius;
			double direction = 2 * Math.PI * i / count - Math.PI / 2 - angle;
			points[i] = new (center.X + distance * Math.Cos (direction), center.Y + distance * Math.Sin (direction));
		}

		g.NewPath ();

		for (int i = 0; i < count; i++) {

			PointD corner = points[i];

			if (roundness == 0) {
				g.LineTo (corner.X, corner.Y);
				continue;
			}

			// The curve begins and ends on the two sides that meet at the corner.
			PointD start = Interpolate (corner, points[(i + count - 1) % count], roundness / 2);
			PointD end = Interpolate (corner, points[(i + 1) % count], roundness / 2);
			PointD control1 = Interpolate (start, corner, 2 / 3d);
			PointD control2 = Interpolate (end, corner, 2 / 3d);
			g.LineTo (start.X, start.Y);
			g.CurveTo (control1.X, control1.Y, control2.X, control2.Y, end.X, end.Y);
		}

		g.ClosePath ();

		static PointD Interpolate (PointD from, PointD to, double fraction)
			=> new (from.X + (to.X - from.X) * fraction, from.Y + (to.Y - from.Y) * fraction);
	}

	public sealed class PolygonData : EffectData
	{
		[Caption ("Corners")]
		[MinimumValue (3), MaximumValue (60)]
		public int Corners { get; set; } = 5;

		[Caption ("Star")]
		public bool IsStar { get; set; } = true;

		[Caption ("Inner Radius of the Star")]
		[MinimumValue (1), MaximumValue (100)]
		public int InnerRadius { get; set; } = 40;

		[Caption ("Size")]
		[MinimumValue (1), MaximumValue (200)]
		public int Size { get; set; } = 80;

		[Caption ("Center")]
		public CenterOffset<double> Center { get; set; }

		[Caption ("Rotation")]
		public DegreesAngle Angle { get; set; } = new (0);

		[Caption ("Rounded Corners")]
		[MinimumValue (0), MaximumValue (100)]
		public int Roundness { get; set; } = 0;

		[Caption ("Fill")]
		public bool Fill { get; set; } = true;

		[Caption ("Fill Color")]
		public Color FillColor { get; set; } = new (0.97, 0.78, 0.2);

		[Caption ("Line Width")]
		[MinimumValue (0), MaximumValue (100)]
		public int LineWidth { get; set; } = 4;

		[Caption ("Line Color")]
		public Color LineColor { get; set; } = Color.Black;

		[Caption ("Draw on the Image")]
		public bool KeepImage { get; set; } = true;
	}
}
