using Cairo;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// All values that determine the appearance of a gradient.
/// </summary>
internal sealed record GradientDrawing
{
	public required GradientType Type { get; init; }
	public required GradientRepeatMode RepeatMode { get; init; }
	public required GradientColorMode ColorMode { get; init; }
	public required PointD Start { get; init; }
	public required PointD End { get; init; }
	public required Color PrimaryColor { get; init; }
	public required Color SecondaryColor { get; init; }

	/// <summary>
	/// Whether the gradient starts with the secondary color.
	/// </summary>
	public required bool IsReversed { get; init; }

	/// <summary>
	/// The blend mode, or null if the gradient replaces the content of the layer.
	/// </summary>
	public required BlendMode? BlendMode { get; init; }

	/// <summary>
	/// Replaces the selected part of the layer by its original content together with the gradient.
	/// </summary>
	/// <param name="original">The content of the layer without the gradient.</param>
	/// <param name="area">The part of the image that is changed.</param>
	public void Draw (Document document, ImageSurface original, RectangleI area)
	{
		if (area.IsEmpty)
			return;

		bool isTransparency = ColorMode == GradientColorMode.Transparency;

		using ImageSurface pixels = CairoExtensions.CreateImageSurface (Format.Argb32, area.Width, area.Height);

		if (isTransparency) {
			using Context g = new (pixels);
			g.Operator = Operator.Source;
			g.SetSourceSurface (original, -area.X, -area.Y);
			g.Paint ();
		}

		Render (pixels, area.Location);

		LayerDrawing layerDrawing = new (document, original, isTransparency ? null : BlendMode);
		using ImageSurface coverage = layerDrawing.Coverage;

		using (Context g = new (coverage)) {
			g.SetSourceColor (new Color (0, 0, 0));
			g.Paint ();
		}

		layerDrawing.PaintLayer (area, g => {
			g.SetSourceSurface (pixels, area.X, area.Y);
			g.Paint ();
		});
	}

	/// <param name="pixels">This has to contain the original content if only the transparency is changed.</param>
	/// <param name="location">The position of the surface in the image.</param>
	internal void Render (ImageSurface pixels, PointI location)
	{
		GradientRenderer renderer = new (Type, RepeatMode, Start, End);

		ColorBgra start = (IsReversed ? SecondaryColor : PrimaryColor).ToColorBgra ();
		ColorBgra end = (IsReversed ? PrimaryColor : SecondaryColor).ToColorBgra ();

		if (ColorMode == GradientColorMode.Transparency)
			renderer.RenderTransparency (pixels, location, start.A, (byte) (255 - end.A), replaceAlpha: BlendMode is null);
		else
			renderer.Render (pixels, location, start, end);
	}
}
