using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Lets the image fade to a color outside of a shape.
/// </summary>
public sealed class VignettePlusEffect (IServiceProvider services) : OptionsEffect<VignettePlusEffect.VignettePlusData> (services)
{
	private readonly ILivePreview live_preview = services.GetService<ILivePreview> ();

	public override string Icon => Resources.Icons.EffectsPhotoVignettePlus;

	public override string Name => Translations.GetString ("Vignette Plus");

	public override string EffectMenuCategory => Translations.GetString ("Photo");

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		RectangleI bounds = live_preview.RenderBounds;
		double centerX = bounds.Left + bounds.Width * (1 + Data.Center.Horizontal) / 2;
		double centerY = bounds.Top + bounds.Height * (1 + Data.Center.Vertical) / 2;
		double size = Data.Size / 100d;
		double radiusX = bounds.Width / 2d * size;
		double radiusY = bounds.Height / 2d * size;
		if (Data.Shape == VignetteShape.Circle)
			radiusX = radiusY = Math.Min (radiusX, radiusY);

		ColorBgra color = Data.Color.ToColorBgra ();
		double softness = Math.Max (1 / Math.Max (1, Math.Min (radiusX, radiusY)), Data.Softness / 100d);
		float strength = Data.Strength / 100f;
		bool isTransparent = Data.Transparent;

		PixelRows.Render (source, destination, area, 1, (y, sourceRow, destinationRow) => {

			double distanceY = Math.Abs (y + 0.5 - centerY) / radiusY;

			for (int i = 0; i < sourceRow.Length; i++) {

				double distanceX = Math.Abs (area.Left + i + 0.5 - centerX) / radiusX;
				double distance = Data.Shape switch {
					VignetteShape.Rectangle => Math.Max (distanceX, distanceY),
					VignetteShape.RoundedRectangle => Math.Pow (Math.Pow (distanceX, 5) + Math.Pow (distanceY, 5), 0.2),
					VignetteShape.Diamond => distanceX + distanceY,
					_ => Math.Sqrt (distanceX * distanceX + distanceY * distanceY),
				};

				float position = (float) Math.Clamp ((distance - 1) / softness + 0.5, 0, 1);
				float share = position * position * (3 - 2 * position) * strength;

				destinationRow[i] = isTransparent
					? sourceRow[i].WithOpacity (1 - share)
					: color.WithOpacity (share).DrawnOn (sourceRow[i]);
			}
		});
	}

	public enum VignetteShape
	{
		Ellipse,
		Circle,
		Rectangle,

		[Caption ("Rounded Rectangle")]
		RoundedRectangle,

		Diamond,
	}

	public sealed class VignettePlusData : EffectData
	{
		[Caption ("Shape")]
		public VignetteShape Shape { get; set; } = VignetteShape.Ellipse;

		[Caption ("Center")]
		public CenterOffset<double> Center { get; set; }

		[Caption ("Size")]
		[MinimumValue (1), MaximumValue (200)]
		public int Size { get; set; } = 95;

		[Caption ("Softness")]
		[MinimumValue (0), MaximumValue (200)]
		public int Softness { get; set; } = 60;

		[Caption ("Color")]
		public Color Color { get; set; } = Color.Black;

		[Caption ("Strength")]
		[MinimumValue (0), MaximumValue (100)]
		public int Strength { get; set; } = 80;

		[Caption ("Fade to Transparency Instead of a Color")]
		public bool Transparent { get; set; } = false;
	}
}
