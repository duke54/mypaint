using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Fills the area with another image.
/// </summary>
public abstract class ImageFillEffect (IServiceProvider services) : OptionsEffect<ImageFillEffect.ImageFillData> (services)
{
	/// <summary>
	/// The image is read by <see cref="BaseEffect.Prepare"/>. It can be set by tests.
	/// </summary>
	internal ImageSurface? Image { get; set; }

	public override string EffectMenuCategory => Translations.GetString ("Fill");

	public override bool IsTileable => false;

	public override void Release () => Image = null;

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		if (Image is not ImageSurface image) {
			source.CopyArea (destination, area);
			return;
		}

		CairoDrawing.Render (source, destination, area, keepImage: true, g => {

			g.Translate (
				area.X + area.Width * (1 + Data.Center.Horizontal) / 2,
				area.Y + area.Height * (1 + Data.Center.Vertical) / 2);
			g.Rotate (-Data.Angle.ToRadians ().Radians);

			double scaleX = area.Width / (double) image.Width;
			double scaleY = area.Height / (double) image.Height;
			(scaleX, scaleY) = Data.Mode switch {
				FillMode.Stretch => (scaleX, scaleY),
				FillMode.Fit => (Math.Min (scaleX, scaleY), Math.Min (scaleX, scaleY)),
				FillMode.Cover => (Math.Max (scaleX, scaleY), Math.Max (scaleX, scaleY)),
				_ => (1, 1),
			};
			g.Scale (scaleX * Data.Scale / 100, scaleY * Data.Scale / 100);

			// The middle of the image is at the center.
			g.Translate (-image.Width / 2d, -image.Height / 2d);

			using SurfacePattern pattern = new (image);
			pattern.Extend = Data.Mode switch {
				FillMode.Tile => Extend.Repeat,
				FillMode.MirroredTile => Extend.Reflect,
				_ => Extend.None,
			};
			pattern.Filter = Filter.Good;

			if (Data.BehindImage)
				g.Operator = Operator.DestOver;
			g.SetSource (pattern);
			g.PaintWithAlpha (Data.Opacity / 100d);
		});
	}

	public enum FillMode
	{
		[Caption ("Repeat")]
		Tile,

		[Caption ("Repeat with Mirrored Copies")]
		MirroredTile,

		[Caption ("Stretch")]
		Stretch,

		[Caption ("Show the Whole Image")]
		Fit,

		[Caption ("Cover the Whole Area")]
		Cover,

		[Caption ("Original Size")]
		Original,
	}

	public sealed class ImageFillData : EffectData
	{
		[Caption ("Mode")]
		public FillMode Mode { get; set; } = FillMode.Tile;

		[Caption ("Scale (Percent)")]
		[MinimumValue (1), MaximumValue (500)]
		public int Scale { get; set; } = 100;

		[Caption ("Angle")]
		public DegreesAngle Angle { get; set; } = new (0);

		[Caption ("Position")]
		public CenterOffset<double> Center { get; set; }

		[Caption ("Opacity")]
		[MinimumValue (0), MaximumValue (100)]
		public int Opacity { get; set; } = 100;

		[Caption ("Only Fill Transparent Parts")]
		public bool BehindImage { get; set; } = false;
	}
}
