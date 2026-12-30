using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Cairo;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// Draws a shape from a catalog. The shape can be moved, resized, rotated, and changed until it is finished.
/// </summary>
public sealed class ShapesTool : BaseTool, IDrawingEditor<ShapeDrawing>
{
	internal const int DEFAULT_CORNER_SIZE = 10;

	private const string SHAPES_DIRECTORY = "Shapes";
	private const double ROTATION_STEP = Math.PI / 12;

	private readonly IToolService tools;
	private readonly IWorkspaceService workspace;
	private readonly IPaletteService palette;
	private readonly IChromeService chrome;

	private readonly ShapeCatalog catalog;
	private readonly ShapeEditHandle handle;

	/// <summary>
	/// The shape that is being edited.
	/// </summary>
	private sealed class Editor
	{
		public required Document Document { get; init; }

		/// <summary>
		/// The content of the layer without the shape.
		/// </summary>
		public required ImageSurface Original { get; init; }
		public required ShapeDrawing Drawing { get; set; }

		/// <summary>
		/// The area in which the shape has been drawn to the layer.
		/// </summary>
		public RectangleI DrawnArea { get; set; } = RectangleI.Zero;

		/// <summary>
		/// The part of the original content that was needed for the last history item.
		/// </summary>
		public LayerBackground? Background { get; set; }
	}

	private Editor? editor;
	private DrawingHistoryItem<ShapeDrawing>? last_history_item;

	// The state of the current mouse operation.
	private ShapeHandlePart drag_part;
	private bool is_dragging;
	private bool is_creating;
	private MouseButton drag_button;
	private PointD drag_start;
	private ShapeDrawing? drawing_before_drag;

	private bool is_updating_toolbar;

	public ShapesTool (IServiceProvider services) : base (services)
	{
		tools = services.GetService<IToolService> ();
		workspace = services.GetService<IWorkspaceService> ();
		palette = services.GetService<IPaletteService> ();
		chrome = services.GetService<IChromeService> ();

		catalog = new ShapeCatalog (System.IO.Path.Combine (Settings.GetUserSettingsDirectory (), SHAPES_DIRECTORY));
		handle = new ShapeEditHandle (workspace);

		palette.PrimaryColorChanged += (_, _) => UpdateColors ();
		palette.SecondaryColorChanged += (_, _) => UpdateColors ();
	}

	public override string Name => Translations.GetString ("Shapes");
	public override string Icon => Pinta.Resources.Icons.ToolShapes;
	public override string WideIcon => Pinta.Resources.Icons.ToolShapesWide;
	public override string StatusBarText => Translations.GetString (
		"Click and drag to draw a shape. Hold Shift for regular proportions, and Ctrl or Alt to draw from the center." +
		"\nDrag the handles to resize or rotate the shape, or drag inside of the shape to move it. Press Enter to finish.");
	public override Gdk.Key ShortcutKey => new (Gdk.Constants.KEY_O);
	public override Gdk.Cursor DefaultCursor => GdkExtensions.CursorFromName (Pinta.Resources.StandardCursors.Crosshair);
	public override int Priority => 41;
	protected override bool ShowAntialiasingButton => true;
	protected override bool ShowAlphaBlendingButton => true;
	protected override bool ShowFillPatternButton => true;
	public override IEnumerable<IToolHandle> Handles => [handle];

	#region Mouse and keyboard

	protected override void OnMouseDown (Document document, ToolMouseEventArgs e)
	{
		if (is_dragging || e.MouseButton is not (MouseButton.Left or MouseButton.Right))
			return;

		ShapeHandlePart part = GetPartAt (e);

		if (part.Action == ShapeHandleAction.None)
			FinishEditing ();

		is_dragging = true;
		is_creating = editor is null;
		drag_part = part;
		drag_button = e.MouseButton;
		drag_start = e.PointDouble;
		drawing_before_drag = editor?.Drawing;
		handle.KeepRotationPlace = part.Action == ShapeHandleAction.Rotate;

		UpdateCursor (part);
	}

	protected override void OnMouseMove (Document document, ToolMouseEventArgs e)
	{
		if (!is_dragging) {
			UpdateCursor (GetPartAt (e));
			return;
		}

		if (is_creating) {

			ShapeBox box = ShapeBox.FromPoints (
				drag_start.Rounded (),
				e.PointDouble.Rounded (),
				e.IsShiftPressed ? Picker.SelectedShape.AspectRatio : null,
				IsCentered (e));

			// A click without a movement doesn't create a shape.
			if (editor is null && box is { Width: 0, Height: 0 })
				return;

			editor ??= new Editor {
				Document = document,
				Original = document.Layers.CurrentUserLayer.Surface.Clone (),
				Drawing = CreateDrawing (box),
			};

			UpdateDrawing (editor, editor.Drawing with { Box = box });
			return;
		}

		if (editor is null || drawing_before_drag is null)
			return;

		UpdateDrawing (editor, drawing_before_drag with { Box = GetDraggedBox (drawing_before_drag.Box, e) });
	}

	protected override void OnMouseUp (Document document, ToolMouseEventArgs e)
	{
		if (!is_dragging || e.MouseButton != drag_button)
			return;

		is_dragging = false;
		handle.KeepRotationPlace = false;

		if (editor is not null) {

			ShowHandle (document, editor.Drawing.Box);

			string text = drag_part.Action switch {
				ShapeHandleAction.Move => Translations.GetString ("Move Shape"),
				ShapeHandleAction.Resize => Translations.GetString ("Resize Shape"),
				ShapeHandleAction.Rotate => Translations.GetString ("Rotate Shape"),
				_ => drawing_before_drag is null ? editor.Drawing.Shape.Name : Name,
			};

			AddHistoryItem (editor, text, drawing_before_drag, mergeKey: null);
		}

		drawing_before_drag = null;
		UpdateCursor (GetPartAt (e));
	}

	protected override bool OnKeyDown (Document document, ToolKeyEventArgs e)
	{
		if (is_dragging)
			return true;

		switch (e.Key.Value) {

			case Gdk.Constants.KEY_Return:
			case Gdk.Constants.KEY_KP_Enter:
			case Gdk.Constants.KEY_Escape:
				if (editor is null)
					return false;
				FinishEditing ();
				return true;

			case Gdk.Constants.KEY_Delete:
			case Gdk.Constants.KEY_BackSpace:
				if (editor is null)
					return false;
				RemoveShape (editor);
				return true;

			case Gdk.Constants.KEY_Left:
				return MoveShape (e, -1, 0);
			case Gdk.Constants.KEY_Right:
				return MoveShape (e, 1, 0);
			case Gdk.Constants.KEY_Up:
				return MoveShape (e, 0, -1);
			case Gdk.Constants.KEY_Down:
				return MoveShape (e, 0, 1);
		}

		if (e.IsAltPressed)
			return false;

		switch (e.Key.Value) {

			case Gdk.Constants.KEY_a when !e.IsControlPressed:
				Picker.SelectNext (1);
				return true;

			case Gdk.Constants.KEY_A when !e.IsControlPressed:
				Picker.SelectNext (-1);
				return true;

			case Gdk.Constants.KEY_bracketleft:
				LineWidthSpin.Value -= e.IsControlPressed ? 5 : 1;
				return true;

			case Gdk.Constants.KEY_bracketright:
				LineWidthSpin.Value += e.IsControlPressed ? 5 : 1;
				return true;
		}

		return false;
	}

	/// <summary>
	/// With the right mouse button, the shape is rotated instead of moved.
	/// </summary>
	private ShapeHandlePart GetPartAt (ToolMouseEventArgs e)
	{
		ShapeHandlePart part = handle.GetPartAt (e.PointDouble);

		return part.Action == ShapeHandleAction.Move && e.MouseButton == MouseButton.Right
			? new (ShapeHandleAction.Rotate)
			: part;
	}

	private void UpdateCursor (ShapeHandlePart part)
		=> SetCursor (handle.GetCursor (part, is_dragging) ?? DefaultCursor);

	private ShapeBox GetDraggedBox (ShapeBox box, ToolMouseEventArgs e)
	{
		PointD position = e.PointDouble;

		switch (drag_part.Action) {

			case ShapeHandleAction.Move:
				return box with { Center = box.Center + (position - drag_start).Rounded () };

			case ShapeHandleAction.Rotate:
				double angle = box.Angle + GetDirection (position, box.Center) - GetDirection (drag_start, box.Center);

				if (e.IsShiftPressed)
					angle = Math.Round (angle / ROTATION_STEP) * ROTATION_STEP;

				return box with { Angle = Math.IEEERemainder (angle, 2 * Math.PI) };

			case ShapeHandleAction.Resize:
				double? aspectRatio =
					e.IsShiftPressed && box.Width != 0 && box.Height != 0
					? Math.Abs (box.Width / box.Height)
					: null;

				return box.Resize (
					drag_part.Horizontal,
					drag_part.Vertical,
					box.Angle == 0 ? position.Rounded () : position,
					aspectRatio,
					IsCentered (e));

			default:
				return box;
		}
	}

	/// <summary>
	/// Some window managers use the Alt key together with the mouse for moving windows.
	/// Therefore, the Ctrl key has the same meaning.
	/// </summary>
	private static bool IsCentered (ToolMouseEventArgs e)
		=> e.IsAltPressed || e.IsControlPressed;

	private static double GetDirection (PointD position, PointD center)
		=> Math.Atan2 (position.Y - center.Y, position.X - center.X);

	private bool MoveShape (ToolKeyEventArgs e, int x, int y)
	{
		if (editor is null)
			return false;

		double distance = e.IsControlPressed ? 10 : 1;
		ShapeBox box = editor.Drawing.Box;

		ChangeDrawing (
			Translations.GetString ("Move Shape"),
			"move",
			drawing => drawing with { Box = box with { Center = box.Center + new PointD (x, y).Scaled (distance) } });

		return true;
	}

	#endregion

	#region Editing

	/// <summary>
	/// Creates a drawing from the values in the toolbar.
	/// </summary>
	private ShapeDrawing CreateDrawing (ShapeBox box)
	{
		(Color outlineColor, Color fillColor) = GetColors (drag_button == MouseButton.Right);

		return new ShapeDrawing {
			Shape = Picker.SelectedShape,
			Box = box,
			Style = (ShapeFillStyle) StyleDropDown.SelectedIndex,
			OutlineColor = outlineColor,
			FillColor = fillColor,
			FillPattern = FillPattern,
			HasSwappedColors = drag_button == MouseButton.Right,
			LineWidth = LineWidthSpin.GetValueAsInt (),
			DashPattern = dash_pattern,
			CornerSize = CornerSizeSpin.GetValueAsInt (),
			UseAntialiasing = UseAntialiasing,
			BlendMode = BlendMode,
		};
	}

	private (Color Outline, Color Fill) GetColors (bool areSwapped)
		=> areSwapped
		? (palette.SecondaryColor, palette.PrimaryColor)
		: (palette.PrimaryColor, palette.SecondaryColor);

	/// <summary>
	/// Replaces the drawing on the layer.
	/// </summary>
	private void UpdateDrawing (Editor editor, ShapeDrawing drawing)
	{
		Document document = editor.Document;

		editor.Drawing = drawing;

		ShapePath path = drawing.CreatePath ();
		RectangleI area = GetVisibleArea (document, drawing.GetArea (path));
		RectangleI changedArea = UnionAreas (editor.DrawnArea, area);

		if (!changedArea.IsEmpty) {

			LayerDrawing layerDrawing = new (document, editor.Original, drawing.BlendMode);

			using ImageSurface coverage = layerDrawing.Coverage;

			if (drawing.BlendMode is null) {
				using Context g = new (coverage);
				drawing.DrawCoverage (g, path);
			}

			using ImageSurface pixels = CairoExtensions.CreateImageSurface (Format.Argb32, changedArea.Width, changedArea.Height);

			using (Context g = new (pixels)) {
				g.Translate (-changedArea.X, -changedArea.Y);
				drawing.Draw (g, path);
			}

			layerDrawing.PaintLayer (changedArea, g => {
				g.SetSourceSurface (pixels, changedArea.X, changedArea.Y);
				g.Paint ();
			});
		}

		editor.DrawnArea = area;

		ShowHandle (document, drawing.Box);
	}

	private void ShowHandle (Document document, ShapeBox box)
	{
		RectangleI changedWindowArea = handle.GetInvalidateRect ();

		handle.Box = box;
		handle.Active = true;

		document.Workspace.InvalidateWindowRect (changedWindowArea.Union (handle.GetInvalidateRect ()));
	}

	/// <summary>
	/// Changes the shape that is being edited, if there is one.
	/// </summary>
	private void ChangeDrawing (string historyText, string mergeKey, Func<ShapeDrawing, ShapeDrawing> change)
	{
		if (editor is null || is_updating_toolbar || is_dragging)
			return;

		ShapeDrawing before = editor.Drawing;
		ShapeDrawing after = change (before);

		if (before == after)
			return;

		UpdateDrawing (editor, after);
		AddHistoryItem (editor, historyText, before, mergeKey);
	}

	private void AddHistoryItem (Editor editor, string text, ShapeDrawing? before, string? mergeKey)
	{
		if (editor.Drawing == before)
			return;

		DocumentHistory history = editor.Document.History;

		RectangleI area = editor.DrawnArea;

		if (before is not null)
			area = UnionAreas (area, GetVisibleArea (editor.Document, before.GetArea (before.CreatePath ())));

		if (mergeKey is not null && history.Current is DrawingHistoryItem<ShapeDrawing> last && last == last_history_item && last.MergeKey == mergeKey) {
			last.After = editor.Drawing;
			last.Background = GetBackground (editor, UnionAreas (area, last.Background?.Area ?? RectangleI.Zero));
			return;
		}

		last_history_item = new DrawingHistoryItem<ShapeDrawing> (
			Icon,
			text,
			this,
			editor.Document.Layers.CurrentUserLayerIndex,
			before,
			editor.Drawing,
			GetBackground (editor, area),
			mergeKey);

		history.PushNewItem (last_history_item);
	}

	/// <summary>
	/// Gets the original content of an area. History items share their copies as far as possible.
	/// </summary>
	private static LayerBackground? GetBackground (Editor editor, RectangleI area)
	{
		if (area.IsEmpty)
			return null;

		if (editor.Background is LayerBackground current) {

			area = area.Union (current.Area);

			if (area == current.Area)
				return current;
		}

		return editor.Background = new LayerBackground (editor.Original, area);
	}

	private void RemoveShape (Editor editor)
	{
		Document document = editor.Document;
		ShapeDrawing before = editor.Drawing;
		LayerBackground? background = GetBackground (editor, editor.DrawnArea);

		FinishEditing ();

		if (background is not null) {
			background.CopyTo (document.Layers.CurrentUserLayer.Surface);
			document.Workspace.Invalidate (background.Area);
		}

		document.History.PushNewItem (new DrawingHistoryItem<ShapeDrawing> (
			Icon,
			Translations.GetString ("Delete Shape"),
			this,
			document.Layers.CurrentUserLayerIndex,
			before,
			after: null,
			background,
			mergeKey: null));
	}

	/// <summary>
	/// Ends the editing of the shape. It is already part of the layer, so nothing else has to be changed.
	/// </summary>
	private void FinishEditing ()
	{
		is_dragging = false;
		handle.KeepRotationPlace = false;
		drawing_before_drag = null;
		last_history_item = null;

		if (editor is null)
			return;

		Document document = editor.Document;
		editor = null;

		RectangleI windowArea = handle.GetInvalidateRect ();
		handle.Active = false;

		if (workspace.HasOpenDocuments && workspace.ActiveDocument == document)
			document.Workspace.InvalidateWindowRect (windowArea);
	}

	void IDrawingEditor<ShapeDrawing>.Restore (int layerIndex, LayerBackground? background, ShapeDrawing? drawing)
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
		ShowInToolBar (drawing);
	}

	private static RectangleI GetVisibleArea (Document document, RectangleI area)
		=> area.Intersect (new RectangleI (0, 0, document.ImageSize.Width, document.ImageSize.Height));

	private static RectangleI UnionAreas (RectangleI a, RectangleI b)
	{
		if (a.IsEmpty)
			return b;

		return b.IsEmpty ? a : a.Union (b);
	}

	protected override void OnCommit (Document? document)
		=> FinishEditing ();

	protected override void OnDeactivated (Document? document, BaseTool? newTool)
		=> FinishEditing ();

	#endregion

	#region Toolbar

	private Gtk.Label? shape_label;
	private ShapePicker? picker;
	private Gtk.Separator? style_separator;
	private Gtk.Label? style_label;
	private ToolBarDropDownButton? style_drop_down;
	private Gtk.Separator? line_width_separator;
	private Gtk.Label? line_width_label;
	private Gtk.SpinButton? line_width_spin;
	private Gtk.Separator? corner_size_separator;
	private Gtk.Label? corner_size_label;
	private Gtk.SpinButton? corner_size_spin;
	private readonly DashPatternBox dash_pattern_box = new ();
	private string dash_pattern = "-";

	private ShapePicker Picker => picker ??= CreatePicker ();
	private ToolBarDropDownButton StyleDropDown => style_drop_down ??= CreateStyleDropDown ();
	private Gtk.SpinButton LineWidthSpin => line_width_spin ??= CreateLineWidthSpin ();
	private Gtk.SpinButton CornerSizeSpin => corner_size_spin ??= CreateCornerSizeSpin ();

	protected override void OnBuildToolBar (Gtk.Box tb)
	{
		base.OnBuildToolBar (tb);

		tb.Append (shape_label ??= CreateLabel (Translations.GetString ("Shape")));
		tb.Append (Picker);
		tb.Append (style_separator ??= GtkExtensions.CreateToolBarSeparator ());
		tb.Append (style_label ??= CreateLabel (Translations.GetString ("Fill Style")));
		tb.Append (StyleDropDown);
		tb.Append (line_width_separator ??= GtkExtensions.CreateToolBarSeparator ());
		tb.Append (line_width_label ??= CreateLabel (Translations.GetString ("Brush width")));
		tb.Append (LineWidthSpin);

		if (dash_pattern_box.SetupToolbar (tb) is Gtk.ComboBoxText dashes) {

			dash_pattern = Settings.GetSetting (SettingNames.DashPattern (SettingPrefix), "-");
			dashes.GetEntry ().SetText (dash_pattern);

			dashes.OnChanged += (_, _) => {
				dash_pattern = dashes.GetActiveText () ?? "-";
				ChangeDrawing (Translations.GetString ("Change Dash Pattern"), "dash", drawing => drawing with { DashPattern = dash_pattern });
			};
		}

		tb.Append (corner_size_separator ??= GtkExtensions.CreateToolBarSeparator ());
		tb.Append (corner_size_label ??= CreateLabel (Translations.GetString ("Corner size")));
		tb.Append (CornerSizeSpin);

		UpdateVisibility ();
	}

	private string SettingPrefix => GetType ().Name.ToLowerInvariant ();

	private static Gtk.Label CreateLabel (string text)
		=> Gtk.Label.New ($" {text}: ");

	private ShapePicker CreatePicker ()
	{
		int index = Settings.GetSetting (SettingNames.SHAPES_SHAPE, 0);

		ShapePicker result = new (
			catalog,
			index >= 0 && index < BuiltInShapes.All.Length ? BuiltInShapes.All[index] : catalog.Find (BuiltInShapes.DEFAULT_ID));

		result.SelectedShapeChanged += (_, _) => {
			UpdateVisibility ();
			ChangeDrawing (Translations.GetString ("Change Shape"), "shape", drawing => drawing with { Shape = result.SelectedShape });
			FocusCanvas ();
		};

		result.ImportRequested += (_, _) => ImportShapes ();

		return result;
	}

	private ToolBarDropDownButton CreateStyleDropDown ()
	{
		ToolBarDropDownButton result = new ();

		// The order has to match the enumeration ShapeFillStyle.
		result.AddItem (Translations.GetString ("Outline Shape"), Pinta.Resources.Icons.FillStyleOutline);
		result.AddItem (Translations.GetString ("Fill Shape"), Pinta.Resources.Icons.FillStyleFill);
		result.AddItem (Translations.GetString ("Fill and Outline Shape"), Pinta.Resources.Icons.FillStyleOutlineFill);

		result.SelectedIndex = Settings.GetSetting (SettingNames.FillStyle (SettingPrefix), 0);

		result.SelectedItemChanged += (_, _) =>
			ChangeDrawing (Translations.GetString ("Change Fill Style"), "style", drawing => drawing with { Style = (ShapeFillStyle) result.SelectedIndex });

		return result;
	}

	private Gtk.SpinButton CreateLineWidthSpin ()
	{
		Gtk.SpinButton result = GtkExtensions.CreateToolBarSpinButton (
			1,
			2000,
			1,
			Settings.GetSetting (SettingNames.BrushWidth (SettingPrefix), DEFAULT_BRUSH_WIDTH));

		result.TooltipText = Translations.GetString ("Change brush width. Shortcut keys: [ ]");

		result.OnValueChanged += (_, _) =>
			ChangeDrawing (Translations.GetString ("Change Brush Width"), "width", drawing => drawing with { LineWidth = result.GetValueAsInt () });

		return result;
	}

	private Gtk.SpinButton CreateCornerSizeSpin ()
	{
		Gtk.SpinButton result = GtkExtensions.CreateToolBarSpinButton (
			0,
			2000,
			1,
			Settings.GetSetting (SettingNames.Radius (SettingPrefix), DEFAULT_CORNER_SIZE));

		result.OnValueChanged += (_, _) =>
			ChangeDrawing (Translations.GetString ("Change Corner Size"), "corner", drawing => drawing with { CornerSize = result.GetValueAsInt () });

		return result;
	}

	/// <summary>
	/// Only shows the corner size if it has an effect on the selected shape.
	/// </summary>
	private void UpdateVisibility ()
	{
		bool usesCornerSize = Picker.SelectedShape.UsesCornerSize;

		CornerSizeSpin.Visible = usesCornerSize;
		corner_size_label?.SetVisible (usesCornerSize);
		corner_size_separator?.SetVisible (usesCornerSize);
	}

	protected override void OnAntialiasingChanged ()
		=> ChangeDrawing (Translations.GetString ("Change Antialiasing"), "antialiasing", drawing => drawing with { UseAntialiasing = UseAntialiasing });

	protected override void OnBlendModeChanged ()
		=> ChangeDrawing (Translations.GetString ("Change Blend Mode"), "blending", drawing => drawing with { BlendMode = BlendMode });

	protected override void OnFillPatternChanged ()
		=> ChangeDrawing (Translations.GetString ("Change Fill"), "fill", drawing => drawing with { FillPattern = FillPattern });

	private void UpdateColors ()
	{
		ChangeDrawing (Translations.GetString ("Change Color"), "color", drawing => {
			(Color outline, Color fill) = GetColors (drawing.HasSwappedColors);
			return drawing with { OutlineColor = outline, FillColor = fill };
		});
	}

	/// <summary>
	/// Shows the values of a restored drawing in the toolbar.
	/// </summary>
	private void ShowInToolBar (ShapeDrawing drawing)
	{
		is_updating_toolbar = true;

		try {
			Picker.SelectedShape = drawing.Shape;
			StyleDropDown.SelectedIndex = (int) drawing.Style;
			LineWidthSpin.Value = drawing.LineWidth;
			CornerSizeSpin.Value = drawing.CornerSize;
			dash_pattern_box.ComboBox?.ComboBox.GetEntry ().SetText (drawing.DashPattern);
			UseAntialiasing = drawing.UseAntialiasing;
			BlendMode = drawing.BlendMode;
			FillPattern = drawing.FillPattern;
		} finally {
			is_updating_toolbar = false;
		}
	}

	private void FocusCanvas ()
	{
		if (workspace.HasOpenDocuments)
			workspace.ActiveWorkspace.GrabFocusToCanvas ();
	}

	/// <summary>
	/// Lets the user choose files with custom shapes, and copies them to the settings directory.
	/// </summary>
	private async void ImportShapes ()
	{
		using Gtk.FileFilter filter = Gtk.FileFilter.New ();
		filter.Name = Translations.GetString ("Shape files");
		filter.AddPattern ("*" + ShapeCatalog.FILE_EXTENSION);
		filter.AddPattern ("*" + ShapeCatalog.FILE_EXTENSION.ToUpperInvariant ());

		using Gio.ListStore filters = Gio.ListStore.New (Gtk.FileFilter.GetGType ());
		filters.Append (filter);

		using Gtk.FileDialog dialog = Gtk.FileDialog.New ();
		dialog.Title = Translations.GetString ("Add Custom Shapes");
		dialog.SetFilters (filters);

		if (await dialog.OpenFilesAsync (chrome.MainWindow) is not IReadOnlyList<Gio.File> files)
			return;

		ShapeDefinition? imported = null;
		StringBuilder errors = new ();

		foreach (Gio.File file in files) {

			string name = file.GetBasename () ?? string.Empty;

			try {
				using GioStream stream = new (file.Read (cancellable: null));
				imported = catalog.Import (stream, name);
			} catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException or GLib.GException) {
				errors.AppendLine ($"{name}: {e.Message}");
			}
		}

		Picker.UpdateShapes ();

		if (imported is not null)
			Picker.SelectedShape = imported;

		if (errors.Length > 0) {
			await chrome.ShowMessageDialog (
				chrome.MainWindow,
				Translations.GetString ("Some shapes could not be added"),
				errors.ToString ());
		}
	}

	protected override void OnSaveSettings (ISettingsService settings)
	{
		base.OnSaveSettings (settings);

		if (picker is not null) {
			// Custom shapes can be removed at any time, so they can't be a default value.
			int index = BuiltInShapes.All.IndexOf (picker.SelectedShape);
			if (index >= 0)
				settings.PutSetting (SettingNames.SHAPES_SHAPE, index);
		}

		if (style_drop_down is not null)
			settings.PutSetting (SettingNames.FillStyle (SettingPrefix), style_drop_down.SelectedIndex);

		if (line_width_spin is not null)
			settings.PutSetting (SettingNames.BrushWidth (SettingPrefix), line_width_spin.GetValueAsInt ());

		if (corner_size_spin is not null)
			settings.PutSetting (SettingNames.Radius (SettingPrefix), corner_size_spin.GetValueAsInt ());

		if (dash_pattern_box.ComboBox is not null)
			settings.PutSetting (SettingNames.DashPattern (SettingPrefix), dash_pattern);
	}

	#endregion
}
