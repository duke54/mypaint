using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Writes a large text with an outline at the top and at the bottom of the image.
/// </summary>
public sealed class MemeMakerEffect (IServiceProvider services) : OptionsEffect<MemeMakerEffect.MemeMakerData> (services)
{
	public override string Icon => Resources.Icons.EffectsPhotoMemeMaker;

	public override string Name => Translations.GetString ("Meme Maker");

	public override string EffectMenuCategory => Translations.GetString ("Photo");

	public override bool IsTileable => false;

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		CairoDrawing.Render (source, destination, area, keepImage: true, g => {
			DrawText (g, area, Data.TopText, isTop: true);
			DrawText (g, area, Data.BottomText, isTop: false);
		});
	}

	private void DrawText (Context g, RectangleI area, string text, bool isTop)
	{
		if (string.IsNullOrWhiteSpace (text))
			return;

		if (Data.Uppercase)
			text = text.ToUpperInvariant ();

		double margin = area.Width * 0.03;
		double size = area.Height * Data.Size / 100d;

		using Pango.Layout layout = CairoDrawing.CreateLayout (g, text.Trim (), Data.Font, size, isBold: true);
		layout.SetWidth (Pango.Functions.UnitsFromDouble (area.Width - 2 * margin));
		layout.SetWrap (Pango.WrapMode.WordChar);
		layout.SetAlignment (Pango.Alignment.Center);
		layout.GetPixelSize (out _, out int height);

		g.MoveTo (area.X + margin, isTop ? area.Y + margin : area.Bottom + 1 - margin - height);
		PangoCairo.Functions.LayoutPath (g, layout);

		// Half of the line is covered by the text.
		g.LineJoin = LineJoin.Round;
		g.LineWidth = size * Data.OutlineWidth / 100 * 2;
		g.SetSourceColor (Data.OutlineColor);
		if (Data.OutlineWidth > 0)
			g.StrokePreserve ();
		g.SetSourceColor (Data.Color);
		g.Fill ();
	}

	public sealed class MemeMakerData : EffectData
	{
		[Caption ("Top Text")]
		[MultiLine]
		public string TopText { get; set; } = "Top text";

		[Caption ("Bottom Text")]
		[MultiLine]
		public string BottomText { get; set; } = "Bottom text";

		[Caption ("Font")]
		[FontName]
		public string Font { get; set; } = "Sans";

		[Caption ("Size (Percent of the Height)")]
		[MinimumValue (2), MaximumValue (50)]
		public int Size { get; set; } = 12;

		[Caption ("Uppercase Letters")]
		public bool Uppercase { get; set; } = true;

		[Caption ("Color")]
		public Color Color { get; set; } = Color.White;

		[Caption ("Outline Color")]
		public Color OutlineColor { get; set; } = Color.Black;

		[Caption ("Outline Width")]
		[MinimumValue (0), MaximumValue (30)]
		public int OutlineWidth { get; set; } = 6;
	}
}
