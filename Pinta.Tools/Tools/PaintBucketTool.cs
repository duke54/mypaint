//
// PaintBucketTool.cs
//
// Author:
//       Jonathan Pobst <monkey@jpobst.com>
//
// Copyright (c) 2010 Jonathan Pobst
//
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in
// all copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
// THE SOFTWARE.

using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Tools;

public sealed class PaintBucketTool : FloodTool, IDrawingEditor<FillDrawing>
{
	private readonly IToolService tools;
	private readonly IWorkspaceService workspace;
	private readonly IPaletteService palette;

	/// <summary>
	/// The fill that is being edited.
	/// </summary>
	private sealed class Editor
	{
		public required Document Document { get; init; }

		/// <summary>
		/// The content of the layer without the fill.
		/// </summary>
		public required ImageSurface Original { get; init; }

		/// <summary>
		/// The whole image without the fill. It is only created if it is needed.
		/// </summary>
		public ImageSurface? Image { get; set; }

		public required FillDrawing Drawing { get; set; }

		/// <summary>
		/// The area of the fill.
		/// </summary>
		public RectangleI DrawnArea { get; set; } = RectangleI.Zero;

		/// <summary>
		/// The part of the original content that was needed for the last history item.
		/// </summary>
		public LayerBackground? Background { get; set; }
	}

	private Editor? editor;
	private DrawingHistoryItem<FillDrawing>? last_history_item;

	public PaintBucketTool (IServiceProvider services) : base (services)
	{
		tools = services.GetService<IToolService> ();
		workspace = services.GetService<IWorkspaceService> ();
		palette = services.GetService<IPaletteService> ();

		palette.PrimaryColorChanged += (_, _) => UpdateColors ();
		palette.SecondaryColorChanged += (_, _) => UpdateColors ();
	}

	public override string Name => Translations.GetString ("Paint Bucket");
	public override string Icon => Pinta.Resources.Icons.ToolPaintBucket;
	public override string StatusBarText => Translations.GetString (
		"Left click to fill a region with the primary color, right click to fill with the secondary color. Hold Shift to fill all similar pixels, and Ctrl to use the colors of the whole image." +
		"\nDrag the handle to move the origin, or change the tolerance and the colors. Press Enter to finish.");
	public override Gdk.Cursor DefaultCursor => Gdk.Cursor.NewFromTexture (Resources.GetIcon ("Cursor.PaintBucket.png"), 21, 21, null);
	public override Gdk.Key ShortcutKey => new (Gdk.Constants.KEY_F);
	public override int Priority => 21;
	protected override bool ShowAlphaBlendingButton => true;
	protected override bool ShowFillPatternButton => true;

	private protected override FloodRegion? CurrentRegion => editor?.Drawing.Region;
	private protected override bool SamplesImageWithControlKey => true;

	private protected override RectangleI? GetLimit (Document document)
		=> document.GetSelectedBounds (canvasOnly: true);

	private protected override void Begin (Document document, FloodRegion region, ToolMouseEventArgs e)
	{
		bool hasSwappedColors = e.MouseButton == MouseButton.Right;

		FillDrawing drawing = new () {
			Region = region,
			Fill = CreateFill (hasSwappedColors),
			HasSwappedColors = hasSwappedColors,
			BlendMode = BlendMode,
		};

		editor = new Editor {
			Document = document,
			Original = document.Layers.CurrentUserLayer.Surface.Clone (),
			Drawing = drawing,
		};

		UpdateDrawing (editor, drawing);
	}

	private ToolFill CreateFill (bool hasSwappedColors)
		=> hasSwappedColors
		? new (palette.SecondaryColor, palette.PrimaryColor, FillPattern)
		: new (palette.PrimaryColor, palette.SecondaryColor, FillPattern);

	private protected override void Update (FloodRegion region)
	{
		if (editor is null)
			return;

		UpdateDrawing (editor, editor.Drawing with { Region = region });
	}

	private protected override void AddHistoryItem (string? text, FloodRegion? before, string? mergeKey)
	{
		if (editor is null)
			return;

		FillDrawing? drawingBefore = before is null ? null : editor.Drawing with { Region = before };
		AddHistoryItem (editor, text ?? Name, drawingBefore, mergeKey);
	}

	/// <summary>
	/// Replaces the drawing on the layer.
	/// </summary>
	private static void UpdateDrawing (Editor editor, FillDrawing drawing)
	{
		editor.Drawing = drawing;

		Document document = editor.Document;

		ImageSurface source = drawing.Region.UsesImage ? GetImage (editor) : editor.Original;
		BitMask pixels = drawing.Region.FindPixels (source, document.GetSelectedBounds (canvasOnly: true), out RectangleI area);

		RectangleI changedArea = BrushStroke.Union (editor.DrawnArea, area);

		LayerDrawing layerDrawing = new (document, editor.Original, drawing.BlendMode);
		using ImageSurface coverage = layerDrawing.Coverage;

		CopyPixels (pixels, coverage, area);
		layerDrawing.UpdateLayer (changedArea, drawing.Fill.SetAsSource);

		editor.DrawnArea = area;
	}

	private static void CopyPixels (BitMask pixels, ImageSurface coverage, RectangleI area)
	{
		int stride = coverage.Stride;
		coverage.Flush ();

		Parallel.For (area.Top, area.Bottom + 1, y => {
			Span<byte> row = coverage.GetData ().Slice (y * stride, pixels.Width);
			for (int x = area.Left; x <= area.Right; ++x) {
				if (pixels.Get (x, y))
					row[x] = byte.MaxValue;
			}
		});

		coverage.MarkDirty ();
	}

	private static ImageSurface GetImage (Editor editor)
	{
		if (editor.Image is not null)
			return editor.Image;

		// The layer already contains the fill, so it is replaced for a moment.
		UserLayer layer = editor.Document.Layers.CurrentUserLayer;
		ImageSurface surface = layer.Surface;

		try {
			layer.Surface = editor.Original;
			return editor.Image = editor.Document.GetFlattenedImage ();
		} finally {
			layer.Surface = surface;
		}
	}

	/// <summary>
	/// Changes the fill that is being edited, if there is one.
	/// </summary>
	private void ChangeDrawing (string historyText, string mergeKey, Func<FillDrawing, FillDrawing> change)
	{
		if (editor is null || IsUpdatingToolBar)
			return;

		FillDrawing before = editor.Drawing;
		FillDrawing after = change (before);

		if (before == after)
			return;

		UpdateDrawing (editor, after);
		AddHistoryItem (editor, historyText, before, mergeKey);
	}

	private void AddHistoryItem (Editor editor, string text, FillDrawing? before, string? mergeKey)
	{
		DocumentHistory history = editor.Document.History;

		// The background has to contain all areas that were changed since the operation was started.
		LayerBackground? background = GetBackground (editor);

		if (mergeKey is not null && last_history_item?.MergeKey == mergeKey && history.Current == last_history_item) {
			last_history_item.After = editor.Drawing;
			last_history_item.Background = background;
			return;
		}

		last_history_item = new DrawingHistoryItem<FillDrawing> (
			Icon,
			text,
			this,
			editor.Document.Layers.CurrentUserLayerIndex,
			before,
			editor.Drawing,
			background,
			mergeKey);

		history.PushNewItem (last_history_item);
	}

	private static LayerBackground? GetBackground (Editor editor)
	{
		RectangleI area = BrushStroke.Union (editor.DrawnArea, editor.Background?.Area ?? RectangleI.Zero);

		if (area.IsEmpty)
			return null;

		if (editor.Background is LayerBackground current && current.Area == area)
			return current;

		return editor.Background = new LayerBackground (editor.Original, area);
	}

	private protected override void Finish ()
	{
		editor = null;
		last_history_item = null;
	}

	void IDrawingEditor<FillDrawing>.Restore (int layerIndex, LayerBackground? background, FillDrawing? drawing)
	{
		Document document = workspace.ActiveDocument;

		FinishEditing ();

		if (drawing is not null) {
			tools.SetCurrentTool (this);

			if (document.Layers.CurrentUserLayerIndex != layerIndex)
				document.Layers.SetCurrentUserLayer (layerIndex);
		}

		ImageSurface layer = document.Layers[layerIndex].Surface;

		if (background is not null) {
			background.CopyTo (layer);
			document.Workspace.Invalidate (background.Area);
		}

		if (drawing is null)
			return;

		editor = new Editor {
			Document = document,
			Original = layer.Clone (),
			Drawing = drawing,
			Background = background,
		};

		UpdateDrawing (editor, drawing);

		UpdateToolBar (drawing.Region, () => {
			BlendMode = drawing.BlendMode;
			FillPattern = drawing.Fill.Pattern;
		});

		ShowHandle ();
	}

	protected override void OnBlendModeChanged ()
		=> ChangeDrawing (Translations.GetString ("Change Blend Mode"), "blending", drawing => drawing with { BlendMode = BlendMode });

	protected override void OnFillPatternChanged ()
		=> ChangeDrawing (Translations.GetString ("Change Fill"), "fill", drawing => drawing with { Fill = drawing.Fill with { Pattern = FillPattern } });

	private void UpdateColors ()
		=> ChangeDrawing (Translations.GetString ("Change Color"), "color", drawing => drawing with { Fill = CreateFill (drawing.HasSwappedColors) });
}

/// <summary>
/// All values that determine the appearance of a fill.
/// </summary>
internal sealed record FillDrawing
{
	public required FloodRegion Region { get; init; }
	public required ToolFill Fill { get; init; }

	/// <summary>
	/// Whether the fill uses the secondary color instead of the primary color.
	/// </summary>
	public required bool HasSwappedColors { get; init; }

	/// <summary>
	/// The blend mode, or null if the fill replaces the content of the layer.
	/// </summary>
	public required BlendMode? BlendMode { get; init; }
}
