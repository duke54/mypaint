using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Draws a grid or a checkerboard, on the image or on a background color.
/// </summary>
public sealed class GridEffect : BaseEffect
{
	public override string Icon => Resources.Icons.EffectsRenderGrid;

	public sealed override bool IsTileable => true;

	public override string Name => Translations.GetString ("Grid / Checkerboard");

	public override bool IsConfigurable => true;

	public override string EffectMenuCategory => Translations.GetString ("Render");

	public GridData Data => (GridData) EffectData!; // NRT - Set in constructor

	private readonly IChromeService chrome;
	private readonly IPaletteService palette;
	private readonly IWorkspaceService workspace;

	private Color? last_primary_color;
	private Color? last_secondary_color;

	public GridEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		palette = services.GetService<IPaletteService> ();
		workspace = services.GetService<IWorkspaceService> ();
		EffectData = new GridData ();
	}

	public override Task<bool> LaunchConfiguration ()
	{
		// Start with the colors of the palette, but keep the ones that were chosen
		// in the dialog until the palette is changed.
		if (last_primary_color != palette.PrimaryColor)
			Data.Color = palette.PrimaryColor;
		if (last_secondary_color != palette.SecondaryColor)
			Data.BackgroundColor = palette.SecondaryColor;

		last_primary_color = palette.PrimaryColor;
		last_secondary_color = palette.SecondaryColor;

		return chrome.LaunchSimpleEffectDialog (this, workspace);
	}

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI roi)
	{
		int canvasWidth = source.Width;
		int cellWidth = Data.CellWidth;
		int cellHeight = Data.Linked ? Data.CellWidth : Data.CellHeight;
		int lineWidth = Data.LineWidth;
		GridPattern pattern = Data.Pattern;
		bool keepImage = Data.KeepImage;

		ColorBgra color = Data.Color.ToColorBgra ();
		ColorBgra background = Data.BackgroundColor.ToColorBgra ();

		ReadOnlySpan<ColorBgra> sourceData = source.GetReadOnlyPixelData ();
		Span<ColorBgra> destinationData = destination.GetPixelData ();

		for (int y = roi.Top; y <= roi.Bottom; y++) {
			for (int x = roi.Left; x <= roi.Right; x++) {
				int index = y * canvasWidth + x;
				ColorBgra below = keepImage ? sourceData[index] : background;
				destinationData[index] = IsDrawn (x, y) ? DrawOver (below, color) : below;
			}
		}

		// === Methods ===

		bool IsDrawn (int x, int y) => pattern switch {
			GridPattern.Checkerboard => (x / cellWidth + y / cellHeight) % 2 == 0,
			GridPattern.HorizontalLines => y % cellHeight < lineWidth,
			GridPattern.VerticalLines => x % cellWidth < lineWidth,
			_ => x % cellWidth < lineWidth || y % cellHeight < lineWidth,
		};
	}

	// Both colors are premultiplied.
	private static ColorBgra DrawOver (ColorBgra below, ColorBgra above)
	{
		int remaining = 255 - above.A;
		return ColorBgra.FromBgra (
			(byte) (above.B + (below.B * remaining + 127) / 255),
			(byte) (above.G + (below.G * remaining + 127) / 255),
			(byte) (above.R + (below.R * remaining + 127) / 255),
			(byte) (above.A + (below.A * remaining + 127) / 255));
	}

	public sealed class GridData : EffectData
	{
		[Caption ("Pattern")]
		public GridPattern Pattern { get; set; } = GridPattern.Grid;

		[Caption ("Cell Width")]
		[MinimumValue (1), MaximumValue (500)]
		public int CellWidth { get; set; } = 20;

		[Caption ("Cell Height")]
		[MinimumValue (1), MaximumValue (500)]
		public int CellHeight { get; set; } = 20;

		// Translators: If this is active, the height is the same as the width.
		[Caption ("Linked")]
		public bool Linked { get; set; } = true;

		[Caption ("Line Width")]
		[MinimumValue (1), MaximumValue (100)]
		public int LineWidth { get; set; } = 1;

		[Caption ("Color")]
		public Color Color { get; set; } = Color.Black;

		[Caption ("Draw on the Image")]
		public bool KeepImage { get; set; } = true;

		[Caption ("Background Color")]
		[Hint ("The background color is used if the pattern isn't drawn on the image.")]
		public Color BackgroundColor { get; set; } = Color.White;
	}

	public enum GridPattern
	{
		[Caption ("Grid")] Grid,
		[Caption ("Checkerboard")] Checkerboard,
		[Caption ("Horizontal Lines")] HorizontalLines,
		[Caption ("Vertical Lines")] VerticalLines,
	}
}
