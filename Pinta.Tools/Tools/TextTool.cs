using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// Adds a text in a new layer. The text and its appearance can be changed until it is finished.
/// </summary>
public sealed class TextTool : BaseTool, ILayerObjectTool<TextDrawing>
{
	/// <summary>
	/// The font sizes that are offered for selection. Other sizes can be entered as text.
	/// </summary>
	private static readonly ImmutableArray<int> font_sizes = [
		8, 9, 10, 11, 12, 14, 16, 18, 20, 22, 24, 26, 28, 36, 48, 72, 84, 96, 108, 144, 192, 216, 288,
	];

	/// <summary>
	/// The time and the distance within which clicks are combined to a double click.
	/// </summary>
	private const int DOUBLE_CLICK_MILLISECONDS = 400;
	private const double DOUBLE_CLICK_DISTANCE = 5;

	/// <summary>
	/// If only a part of a text is visible because of a selection, a click has to be near to this part.
	/// </summary>
	private const int CLIPPED_TEXT_DISTANCE = 10;

	private const uint CURSOR_BLINK_MILLISECONDS = 600;

	private enum DragMode
	{
		None,
		SelectText,
		MoveText,
	}

	private readonly IToolService tools;
	private readonly IPaletteService palette;
	private readonly IWorkspaceService workspace;
	private readonly PreferencesManager preferences;

	private readonly Gtk.IMMulticontext im_context;
	private readonly TextEditHandle handle;

	/// <summary>
	/// The text that is being edited. Its own layer doesn't exist as long as the text is empty.
	/// </summary>
	private LayerObjectEditor<TextDrawing>? editor;
	private TextDrawing? drawing;
	private TextLayout? layout;
	private TextEngine engine = new ();

	/// <summary>
	/// The text without the characters of an input method that are not confirmed yet.
	/// This is null if there are no such characters.
	/// </summary>
	private TextEngine? engine_before_preedit;

	/// <summary>
	/// The text before the preview of a font. This is null if there is no preview.
	/// </summary>
	private TextEngine? engine_before_preview;

	// The state of the current mouse operation.
	private DragMode drag_mode;
	private MouseButton drag_button;
	private PointD drag_start;
	private PointI position_before_drag;

	private long last_click_time;
	private PointD last_click_point;
	private int click_count;

	private uint blink_timer;

	private bool is_updating_toolbar;

	public TextTool (IServiceProvider services) : base (services)
	{
		tools = services.GetService<IToolService> ();
		palette = services.GetService<IPaletteService> ();
		workspace = services.GetService<IWorkspaceService> ();
		preferences = services.GetService<PreferencesManager> ();

		handle = new TextEditHandle (workspace);

		im_context = Gtk.IMMulticontext.New ();
		im_context.OnCommit += HandleTextTyped;
		im_context.OnPreeditChanged += HandlePreeditChanged;
		im_context.OnPreeditEnd += (_, _) => CancelPreedit ();

		palette.PrimaryColorChanged += (_, _) =>
			ChangeFormat (Translations.GetString ("Change Color"), "primary color", format => format with { Color = palette.PrimaryColor });

		palette.SecondaryColorChanged += (_, _) =>
			ChangeDrawing (Translations.GetString ("Change Color"), "secondary color", drawing => drawing with { SecondaryColor = palette.SecondaryColor });
	}

	public override string Name => Translations.GetString ("Text");
	public override string Icon => Pinta.Resources.Icons.ToolText;
	public override string StatusBarText => Translations.GetString (
		"Click to place the text cursor, then type the text." +
		"\nClick an existing text to change it again. Hold Ctrl to add a new text at the same place." +
		"\nTo move the text, drag the icon next to it, or click the icon and use the arrow keys. Alt + arrow keys also move the text. Press Escape to finish.");
	public override Gdk.Key ShortcutKey => new (Gdk.Constants.KEY_T);
	public override Gdk.Cursor DefaultCursor => GdkExtensions.CursorFromName (Pinta.Resources.StandardCursors.Text);
	public override int Priority => 37;
	protected override bool ShowAntialiasingButton => true;
	protected override bool ShowAlphaBlendingButton => true;
	protected override bool ShowFillPatternButton => true;
	public override IEnumerable<IToolHandle> Handles => [handle];
	public override bool HasUnfinishedChanges => editor is not null;

	// While a text is edited, the spacebar adds a space.
	public override bool UsesSpacebar => editor is not null;

	#region Mouse

	protected override void OnMouseDown (Document document, ToolMouseEventArgs e)
	{
		if (drag_mode != DragMode.None || e.MouseButton is not (MouseButton.Left or MouseButton.Right))
			return;

		drag_button = e.MouseButton;
		drag_start = e.PointDouble;

		// The right button moves the text from any position.
		if (drawing is not null && (e.MouseButton == MouseButton.Right || handle.GetPartAt (e.PointDouble) == TextHandlePart.Move)) {
			CancelPreedit ();
			drag_mode = DragMode.MoveText;
			position_before_drag = drawing.Position;
			SetIconActive (e.MouseButton == MouseButton.Left);
			UpdateMouseCursor (e.PointDouble);
			return;
		}

		if (e.MouseButton != MouseButton.Left)
			return;

		UpdateClickCount (e);

		if (handle.GetPartAt (e.PointDouble) == TextHandlePart.Text) {
			PlaceCursor (e);
		} else {
			FinishEditing ();

			if (!e.IsControlPressed && FindTextAt (document, e.Point) is PlacedLayerObject<TextDrawing> found) {
				EditAgain (document, found);
				PlaceCursor (e);
				ShowColors ();
			} else {
				StartEditing (document, e.Point);
			}
		}

		drag_mode = DragMode.SelectText;
	}

	protected override void OnMouseMove (Document document, ToolMouseEventArgs e)
	{
		if (drawing is null || drag_mode == DragMode.None) {
			UpdateMouseCursor (e.PointDouble);
			return;
		}

		switch (drag_mode) {

			case DragMode.MoveText:
				PointD distance = e.PointDouble - drag_start;
				ShowDrawing (drawing with {
					Position = new (
						position_before_drag.X + (int) Math.Round (distance.X),
						position_before_drag.Y + (int) Math.Round (distance.Y)),
				});
				break;

			case DragMode.SelectText when click_count == 1:
				engine.SetCursorPosition (GetTextPosition (e.Point), clearSelection: false);
				HandleCursorMoved ();
				break;
		}
	}

	protected override void OnMouseUp (Document document, ToolMouseEventArgs e)
	{
		if (drag_mode == DragMode.None || e.MouseButton != drag_button)
			return;

		if (drag_mode == DragMode.MoveText)
			editor?.Record (Translations.GetString ("Move Text"), mergeKey: null);

		drag_mode = DragMode.None;
		UpdateMouseCursor (e.PointDouble);
	}

	private void UpdateClickCount (ToolMouseEventArgs e)
	{
		long time = Environment.TickCount64;

		bool isRepeated =
			time - last_click_time <= DOUBLE_CLICK_MILLISECONDS
			&& e.WindowPoint.Distance (last_click_point) <= DOUBLE_CLICK_DISTANCE;

		click_count = isRepeated ? click_count % 3 + 1 : 1;
		last_click_time = time;
		last_click_point = e.WindowPoint;
	}

	private void PlaceCursor (ToolMouseEventArgs e)
	{
		CancelPreedit ();
		SetIconActive (false);

		engine.SetCursorPosition (GetTextPosition (e.Point), clearSelection: !e.IsShiftPressed);

		if (click_count == 2)
			engine.SelectWord ();
		else if (click_count == 3)
			engine.SelectLine ();

		HandleCursorMoved ();
	}

	private TextPosition GetTextPosition (PointI point)
	{
		if (drawing is null || layout is null)
			return default;

		PointI relative = new (point.X - drawing.Position.X, point.Y - drawing.Position.Y);
		return engine.UTF8IndexToPosition (layout.PointToIndex (relative));
	}

	private void UpdateMouseCursor (PointD position)
	{
		bool isMoving = drag_mode == DragMode.MoveText || handle.GetPartAt (position) == TextHandlePart.Move;
		SetCursor (isMoving ? GdkExtensions.CursorFromName (Pinta.Resources.StandardCursors.Move) : DefaultCursor);
	}

	private void SetIconActive (bool isActive)
	{
		if (handle.IsIconActive == isActive)
			return;

		handle.IsIconActive = isActive;
		UpdateHandle ();
	}

	#endregion

	#region Keyboard

	protected override bool OnKeyDown (Document document, ToolKeyEventArgs e)
	{
		if (editor is null)
			return false;

		// The mouse button has to be released first.
		if (drag_mode != DragMode.None)
			return !e.IsControlPressed;

		// An input method can use all keys, for example the Enter key to confirm its characters.
		if (engine_before_preedit is not null && e.Event is not null && im_context.FilterKeypress (e.Event))
			return true;

		if (e.IsAltPressed || handle.IsIconActive) {

			int distance = e.IsControlPressed ? 10 : 1;

			switch (e.Key.Value) {
				case Gdk.Constants.KEY_Left or Gdk.Constants.KEY_KP_Left:
					return MoveText (-distance, 0);
				case Gdk.Constants.KEY_Right or Gdk.Constants.KEY_KP_Right:
					return MoveText (distance, 0);
				case Gdk.Constants.KEY_Up or Gdk.Constants.KEY_KP_Up:
					return MoveText (0, -distance);
				case Gdk.Constants.KEY_Down or Gdk.Constants.KEY_KP_Down:
					return MoveText (0, distance);
			}
		}

		if (e.IsAltPressed)
			return false;

		if (HandleKey (e)) {
			SetIconActive (false);
			return true;
		}

		return !e.IsControlPressed && e.Event is not null && im_context.FilterKeypress (e.Event);
	}

	private bool HandleKey (ToolKeyEventArgs e)
	{
		bool control = e.IsControlPressed;
		bool shift = e.IsShiftPressed;

		switch (e.Key.Value) {

			case Gdk.Constants.KEY_Escape:
				FinishEditing ();
				return true;

			case Gdk.Constants.KEY_BackSpace:
				engine.PerformBackspace (control);
				HandleTextChanged (Translations.GetString ("Delete Text"), "delete");
				return true;

			case Gdk.Constants.KEY_Delete or Gdk.Constants.KEY_KP_Delete when !shift:
				engine.PerformDelete ();
				HandleTextChanged (Translations.GetString ("Delete Text"), "delete");
				return true;

			case Gdk.Constants.KEY_Return or Gdk.Constants.KEY_KP_Enter:
				engine.PerformEnter ();
				HandleTextChanged (Name, "typing");
				editor?.EndMerging ();
				return true;

			case Gdk.Constants.KEY_Left or Gdk.Constants.KEY_KP_Left:
				engine.PerformLeft (control, shift);
				break;

			case Gdk.Constants.KEY_Right or Gdk.Constants.KEY_KP_Right:
				engine.PerformRight (control, shift);
				break;

			case Gdk.Constants.KEY_Up or Gdk.Constants.KEY_KP_Up:
				engine.PerformUp (shift);
				break;

			case Gdk.Constants.KEY_Down or Gdk.Constants.KEY_KP_Down:
				engine.PerformDown (shift);
				break;

			case Gdk.Constants.KEY_Home or Gdk.Constants.KEY_KP_Home:
				engine.PerformHome (control, shift);
				break;

			case Gdk.Constants.KEY_End or Gdk.Constants.KEY_KP_End:
				engine.PerformEnd (control, shift);
				break;

			case Gdk.Constants.KEY_Page_Up or Gdk.Constants.KEY_Page_Down or Gdk.Constants.KEY_Tab when !control:
				return true;

			case Gdk.Constants.KEY_a or Gdk.Constants.KEY_A when control:
				engine.SelectAll ();
				break;

			case Gdk.Constants.KEY_b or Gdk.Constants.KEY_B when control:
				BoldButton.Toggle ();
				return true;

			case Gdk.Constants.KEY_i or Gdk.Constants.KEY_I when control && !shift:
				ItalicButton.Toggle ();
				return true;

			case Gdk.Constants.KEY_u or Gdk.Constants.KEY_U when control:
				UnderlineButton.Toggle ();
				return true;

			case Gdk.Constants.KEY_Insert when shift:
				PasteText (GdkExtensions.GetDefaultClipboard ());
				return true;

			case Gdk.Constants.KEY_Insert when control:
				engine.PerformCopy (GdkExtensions.GetDefaultClipboard ());
				return true;

			default:
				return false;
		}

		HandleCursorMoved ();
		return true;
	}

	private bool MoveText (int x, int y)
	{
		CancelPreedit ();

		ChangeDrawing (
			Translations.GetString ("Move Text"),
			"move",
			drawing => drawing with { Position = new (drawing.Position.X + x, drawing.Position.Y + y) });

		return true;
	}

	private void HandleTextTyped (Gtk.IMContext sender, Gtk.IMContext.CommitSignalArgs args)
	{
		if (editor is null)
			return;

		// The typed text replaces the characters that were not confirmed.
		engine = engine_before_preedit ?? engine;
		engine_before_preedit = null;

		SetIconActive (false);
		engine.InsertText (args.Str);
		HandleTextChanged (Name, "typing");

		// Each word can be undone separately.
		if (args.Str.All (char.IsWhiteSpace))
			editor.EndMerging ();

		im_context.Reset ();
	}

	/// <summary>
	/// Shows the characters of an input method that are not confirmed yet.
	/// </summary>
	private void HandlePreeditChanged (Gtk.IMContext sender, EventArgs args)
	{
		if (editor is null || drawing is null)
			return;

		im_context.GetPreeditString (out string text, out _, out _);

		if (string.IsNullOrEmpty (text)) {
			CancelPreedit ();
			return;
		}

		engine_before_preedit ??= engine;
		engine = engine_before_preedit.Clone ();
		engine.InsertText (text);
		ShowDrawing (drawing);
	}

	private void CancelPreedit ()
	{
		if (engine_before_preedit is null)
			return;

		engine = engine_before_preedit;
		engine_before_preedit = null;
		im_context.Reset ();

		if (drawing is not null)
			ShowDrawing (drawing);
	}

	#endregion

	#region Clipboard and history

	protected override async Task<bool> OnHandlePaste (Document document, Gdk.Clipboard cb)
	{
		if (editor is null)
			return false;

		CancelPreedit ();

		LayerObjectEditor<TextDrawing> current = editor;

		if (!await engine.PerformPaste (cb) || editor != current)
			return false;

		HandleTextChanged (Translations.GetString ("Paste Text"), mergeKey: null);
		return true;
	}

	private async void PasteText (Gdk.Clipboard clipboard)
	{
		if (workspace.HasOpenDocuments)
			await OnHandlePaste (workspace.ActiveDocument, clipboard);
	}

	protected override bool OnHandleCopy (Document document, Gdk.Clipboard cb)
	{
		if (editor is null)
			return false;

		engine.PerformCopy (cb);
		return true;
	}

	protected override bool OnHandleCut (Document document, Gdk.Clipboard cb)
	{
		if (editor is null)
			return false;

		CancelPreedit ();
		engine.PerformCut (cb);
		HandleTextChanged (Translations.GetString ("Cut Text"), mergeKey: null);
		return true;
	}

	protected override bool OnHandleUndo (Document document)
	{
		PrepareForHistory ();
		return false;
	}

	protected override bool OnHandleRedo (Document document)
	{
		PrepareForHistory ();
		return false;
	}

	/// <summary>
	/// An empty text doesn't have a history item, so the next one can belong to something else.
	/// </summary>
	private void PrepareForHistory ()
	{
		CancelPreedit ();

		if (engine.IsEmpty || drag_mode != DragMode.None)
			FinishEditing ();
	}

	#endregion

	#region Editing

	private void StartEditing (Document document, PointI point)
	{
		editor = new LayerObjectEditor<TextDrawing> (this, Icon, document, preferences.SeparateObjectLayers);

		engine = new TextEngine ();
		engine.SetContent (TextContent.Empty, CreateFormat ());

		TextDrawing newDrawing = new () {
			Content = TextContent.Empty,
			Position = point,
			Alignment = Alignment,
			Style = Style,
			OutlineWidth = OutlineWidthSpin.GetValueAsInt (),
			SecondaryColor = palette.SecondaryColor,
			FillPattern = FillPattern,
			UseAntialiasing = UseAntialiasing,
			BlendMode = BlendMode,
			Clip = document.Selection.Visible ? document.Selection.Clone () : null,
		};

		// The mouse pointer is in the middle of the line.
		int height = newDrawing.CreateLayout (engine.TypingFormat).GetCursorRectangle (0).Height;

		BeginInput ();
		ShowDrawing (newDrawing with { Position = point with { Y = point.Y - height / 2 } });
	}

	/// <summary>
	/// Finds the uppermost text at a point that can be edited again.
	/// </summary>
	private static PlacedLayerObject<TextDrawing>? FindTextAt (Document document, PointI point)
		=> LayerObjectFinder
		.Find<TextDrawing> (document.Layers.UserLayers, point)
		.FirstOrDefault (text =>
			text.Object.Contains (point)
			&& (text.Object.Clip is null || LayerObjectFinder.HasPixelsNear (text.Layer.Surface, point, CLIPPED_TEXT_DISTANCE)));

	private void EditAgain (Document document, PlacedLayerObject<TextDrawing> text)
	{
		document.Layers.SetCurrentUserLayer (text.LayerIndex);
		Edit (new LayerObjectEditor<TextDrawing> (this, Icon, document, text));
	}

	/// <summary>
	/// Selects the colors of the text at the cursor in the palette.
	/// </summary>
	private void ShowColors ()
	{
		if (drawing is null)
			return;

		is_updating_toolbar = true;

		try {
			palette.SetColor (setPrimary: true, engine.CurrentFormat.Color, addToRecent: false);
			palette.SetColor (setPrimary: false, drawing.SecondaryColor, addToRecent: false);
		} finally {
			is_updating_toolbar = false;
		}
	}

	void ILayerObjectTool<TextDrawing>.Edit (LayerObjectEditor<TextDrawing> editor)
		=> Edit (editor);

	private void Edit (LayerObjectEditor<TextDrawing> editor)
	{
		tools.SetCurrentTool (this);

		TextDrawing restored = editor.Object!;

		this.editor = editor;
		engine.SetContent (restored.Content, restored.Content.Runs[^1].Format);

		BeginInput ();
		ShowInToolBar (restored);
		ShowDrawing (restored);
	}

	private void BeginInput ()
	{
		handle.Active = true;
		handle.IsIconActive = false;

		im_context.SetClientWidget (workspace.ActiveWorkspace.Canvas);
		im_context.FocusIn ();

		if (blink_timer == 0) {
			blink_timer = GLib.Functions.TimeoutAdd (GLib.Constants.PRIORITY_DEFAULT, CURSOR_BLINK_MILLISECONDS, () => {
				handle.IsCursorVisible = !handle.IsCursorVisible;
				InvalidateHandle ();
				return true;
			});
		}
	}

	/// <summary>
	/// Ends the editing of the text. It is already part of the image, so nothing else has to be changed.
	/// </summary>
	private void FinishEditing ()
	{
		CancelPreedit ();
		EndFontPreview ();

		drag_mode = DragMode.None;

		if (editor is null)
			return;

		// The mouse button could still be pressed.
		editor.Record (Name, mergeKey: null);

		InvalidateHandle ();

		editor = null;
		drawing = null;
		layout = null;
		handle.Active = false;

		if (blink_timer > 0) {
			GLib.Source.Remove (blink_timer);
			blink_timer = 0;
		}

		im_context.FocusOut ();
		im_context.SetClientWidget (null);
	}

	void ILayerObjectTool<TextDrawing>.FinishEditing ()
		=> FinishEditing ();

	/// <summary>
	/// Shows the current text with changed properties.
	/// </summary>
	private void ShowDrawing (TextDrawing changed)
	{
		if (editor is null)
			return;

		drawing = changed with { Content = engine.Content };
		layout = drawing.CreateLayout (engine.TypingFormat);
		editor.Update (drawing.Content.IsEmpty ? null : drawing);

		UpdateHandle ();
	}

	private void HandleTextChanged (string historyText, string? mergeKey)
	{
		if (editor is null || drawing is null)
			return;

		ShowDrawing (drawing);
		editor.Record (historyText, mergeKey);
		ShowFormat (engine.CurrentFormat);
	}

	private void HandleCursorMoved ()
	{
		editor?.EndMerging ();
		UpdateHandle ();
		ShowFormat (engine.CurrentFormat);
	}

	/// <summary>
	/// Changes the properties of the whole text, if it is being edited.
	/// </summary>
	private void ChangeDrawing (string historyText, string mergeKey, Func<TextDrawing, TextDrawing> change)
	{
		if (editor is null || drawing is null || is_updating_toolbar || drag_mode != DragMode.None)
			return;

		CancelPreedit ();
		ShowDrawing (change (drawing));
		editor.Record (historyText, mergeKey);
	}

	/// <summary>
	/// Changes the format of the selected characters, or of the whole text if nothing is selected.
	/// </summary>
	private void ChangeFormat (string historyText, string mergeKey, Func<TextFormat, TextFormat> change)
	{
		if (editor is null || is_updating_toolbar)
			return;

		CancelPreedit ();
		engine.ChangeFormat (change);

		ChangeDrawing (historyText, mergeKey, drawing => drawing);
	}

	/// <summary>
	/// Shows the text with a different font without a history item.
	/// </summary>
	/// <param name="fontName">The font, or null to end the preview.</param>
	private void PreviewFont (string? fontName)
	{
		if (fontName is null) {
			EndFontPreview ();
			return;
		}

		if (editor is null || drawing is null)
			return;

		CancelPreedit ();

		engine_before_preview ??= engine;
		engine = engine_before_preview.Clone ();
		engine.ChangeFormat (format => format with { FontName = fontName });
		ShowDrawing (drawing);
	}

	private void EndFontPreview ()
	{
		if (engine_before_preview is null)
			return;

		engine = engine_before_preview;
		engine_before_preview = null;

		if (drawing is not null)
			ShowDrawing (drawing);
	}

	private void UpdateHandle ()
	{
		if (drawing is null || layout is null)
			return;

		InvalidateHandle ();

		PointI position = drawing.Position;

		RectangleI Move (RectangleI area)
			=> area with { X = area.X + position.X, Y = area.Y + position.Y };

		handle.TextArea = Move (layout.Bounds);
		handle.Cursor = Move (layout.GetCursorRectangle (engine.PositionToUTF8Index (engine.CurrentPosition)));
		handle.IsCursorVisible = true;
		handle.Selection = [.. engine.SelectionRegions.Select (region => Move (layout.GetRangeRectangle (
			engine.PositionToUTF8Index (region.Start),
			engine.PositionToUTF8Index (region.End))))];

		InvalidateHandle ();
	}

	private void InvalidateHandle ()
	{
		if (editor is not null && workspace.HasOpenDocuments && workspace.ActiveDocument == editor.Document)
			editor.Document.Workspace.InvalidateWindowRect (handle.GetInvalidateRect ());
	}

	protected override void OnCommit (Document? document)
	{
		if (editor is not { IsChangingLayers: true })
			FinishEditing ();
	}

	protected override void OnDeactivated (Document? document, BaseTool? newTool)
		=> FinishEditing ();

	#endregion

	#region Toolbar

	private Gtk.Label? font_label;
	private FontPicker? font_picker;
	private ToolBarComboBox? size_combo_box;
	private Gtk.Separator? format_separator;
	private Gtk.ToggleButton? bold_button;
	private Gtk.ToggleButton? italic_button;
	private Gtk.ToggleButton? underline_button;
	private Gtk.ToggleButton? strikethrough_button;
	private Gtk.Separator? alignment_separator;
	private Gtk.ToggleButton? left_button;
	private Gtk.ToggleButton? center_button;
	private Gtk.ToggleButton? right_button;
	private Gtk.Separator? style_separator;
	private Gtk.Label? style_label;
	private ToolBarDropDownButton? style_drop_down;
	private Gtk.Separator? outline_separator;
	private Gtk.Label? outline_label;
	private Gtk.SpinButton? outline_width_spin;

	private double font_size = TextFormat.Default.FontSize;

	private FontPicker FontPicker => font_picker ??= CreateFontPicker ();
	private ToolBarComboBox SizeComboBox => size_combo_box ??= CreateSizeComboBox ();

	private Gtk.ToggleButton BoldButton => bold_button ??= CreateFormatButton (
		Pinta.Resources.StandardIcons.FormatTextBold,
		Translations.GetString ("Bold"),
		SettingNames.TEXT_BOLD,
		(format, isActive) => format with { IsBold = isActive });

	private Gtk.ToggleButton ItalicButton => italic_button ??= CreateFormatButton (
		Pinta.Resources.StandardIcons.FormatTextItalic,
		Translations.GetString ("Italic"),
		SettingNames.TEXT_ITALIC,
		(format, isActive) => format with { IsItalic = isActive });

	private Gtk.ToggleButton UnderlineButton => underline_button ??= CreateFormatButton (
		Pinta.Resources.StandardIcons.FormatTextUnderline,
		Translations.GetString ("Underline"),
		SettingNames.TEXT_UNDERLINE,
		(format, isActive) => format with { IsUnderlined = isActive });

	private Gtk.ToggleButton StrikethroughButton => strikethrough_button ??= CreateFormatButton (
		Pinta.Resources.StandardIcons.FormatTextStrikethrough,
		Translations.GetString ("Strikethrough"),
		SettingNames.TEXT_STRIKETHROUGH,
		(format, isActive) => format with { IsStruckThrough = isActive });

	private Gtk.ToggleButton LeftButton => left_button ??= CreateAlignmentButton (
		Pinta.Resources.StandardIcons.FormatJustifyLeft,
		Translations.GetString ("Left Align"),
		TextAlignment.Left);

	private Gtk.ToggleButton CenterButton => center_button ??= CreateAlignmentButton (
		Pinta.Resources.StandardIcons.FormatJustifyCenter,
		Translations.GetString ("Center Align"),
		TextAlignment.Center);

	private Gtk.ToggleButton RightButton => right_button ??= CreateAlignmentButton (
		Pinta.Resources.StandardIcons.FormatJustifyRight,
		Translations.GetString ("Right Align"),
		TextAlignment.Right);

	private ToolBarDropDownButton StyleDropDown => style_drop_down ??= CreateStyleDropDown ();
	private Gtk.SpinButton OutlineWidthSpin => outline_width_spin ??= CreateOutlineWidthSpin ();

	private TextAlignment Alignment =>
		RightButton.Active ? TextAlignment.Right
		: CenterButton.Active ? TextAlignment.Center
		: TextAlignment.Left;

	private TextStyle Style => (TextStyle) StyleDropDown.SelectedIndex;

	protected override void OnBuildToolBar (Gtk.Box tb)
	{
		base.OnBuildToolBar (tb);

		tb.Append (font_label ??= CreateLabel (Translations.GetString ("Font")));
		tb.Append (FontPicker);
		tb.Append (SizeComboBox);
		tb.Append (format_separator ??= GtkExtensions.CreateToolBarSeparator ());
		tb.Append (BoldButton);
		tb.Append (ItalicButton);
		tb.Append (UnderlineButton);
		tb.Append (StrikethroughButton);
		tb.Append (alignment_separator ??= GtkExtensions.CreateToolBarSeparator ());
		tb.Append (LeftButton);
		tb.Append (CenterButton);
		tb.Append (RightButton);
		tb.Append (style_separator ??= GtkExtensions.CreateToolBarSeparator ());
		tb.Append (style_label ??= CreateLabel (Translations.GetString ("Text Style")));
		tb.Append (StyleDropDown);
		tb.Append (outline_separator ??= GtkExtensions.CreateToolBarSeparator ());
		tb.Append (outline_label ??= CreateLabel (Translations.GetString ("Outline width")));
		tb.Append (OutlineWidthSpin);

		UpdateVisibility ();
	}

	private static Gtk.Label CreateLabel (string text)
		=> Gtk.Label.New ($" {text}: ");

	private FontPicker CreateFontPicker ()
	{
		TextFormat font = TextFormat.FromFontDescription (Settings.GetSetting (SettingNames.TEXT_FONT, Gtk.Settings.GetDefault ()!.GtkFontName!));

		SizeComboBox.ComboBox.GetEntry ().SetText (FormatSize (font.FontSize));

		FontPicker result = new (font.FontName) { FocusOnClick = false };

		result.PreviewChanged += PreviewFont;
		result.SelectedFontChanged += (_, _) =>
			ChangeFormat (Translations.GetString ("Change Font"), "font", format => format with { FontName = result.SelectedFont });

		return result;
	}

	private ToolBarComboBox CreateSizeComboBox ()
	{
		ToolBarComboBox result = new (70, -1, true, font_sizes.Select (size => size.ToString (CultureInfo.CurrentCulture)));
		result.ComboBox.TooltipText = Translations.GetString ("Font size");

		Gtk.Entry entry = result.ComboBox.GetEntry ();
		entry.WidthChars = 4;
		entry.MaxWidthChars = 4;
		entry.SetText (FormatSize (font_size));
		entry.OnActivate += (_, _) => ToolBarDropDownButton.FocusCanvas ();

		result.ComboBox.OnChanged += (_, _) => {

			if (!double.TryParse (result.ComboBox.GetActiveText (), NumberStyles.Float, CultureInfo.CurrentCulture, out double size))
				return;

			if (size <= 0 || size > TextDrawing.MAXIMUM_FONT_SIZE)
				return;

			font_size = size;
			ChangeFormat (Translations.GetString ("Change Font Size"), "size", format => format with { FontSize = size });
		};

		return result;
	}

	private static string FormatSize (double size)
		=> size.ToString ("0.##", CultureInfo.CurrentCulture);

	private Gtk.ToggleButton CreateFormatButton (string icon, string text, string setting, Func<TextFormat, bool, TextFormat> change)
	{
		Gtk.ToggleButton result = new () {
			IconName = icon,
			TooltipText = text,
			CanFocus = false,
			Active = Settings.GetSetting (setting, false),
		};

		result.OnToggled += (_, _) => ChangeFormat (text, setting, format => change (format, result.Active));

		return result;
	}

	private Gtk.ToggleButton CreateAlignmentButton (string icon, string text, TextAlignment alignment)
	{
		Gtk.ToggleButton result = new () {
			IconName = icon,
			TooltipText = text,
			CanFocus = false,
			Active = Settings.GetSetting (SettingNames.TEXT_ALIGNMENT, (int) TextAlignment.Left) == (int) alignment,
		};

		// Exactly one of the buttons is always active.
		if (alignment != TextAlignment.Left)
			result.SetGroup (LeftButton);

		result.OnToggled += (_, _) => {
			if (result.Active)
				ChangeAlignment (text, alignment);
		};

		return result;
	}

	private void ChangeAlignment (string historyText, TextAlignment alignment)
	{
		ChangeDrawing (historyText, "alignment", drawing => {

			// The text stays at its place, although its position refers to a different side.
			TextDrawing changed = drawing with { Alignment = alignment };
			int offset = drawing.CreateLayout ().Bounds.X - changed.CreateLayout ().Bounds.X;
			return changed with { Position = drawing.Position with { X = drawing.Position.X + offset } };
		});
	}

	private ToolBarDropDownButton CreateStyleDropDown ()
	{
		ToolBarDropDownButton result = new ();

		// The order has to match the enumeration TextStyle.
		result.AddItem (Translations.GetString ("Normal"), Pinta.Resources.Icons.FillStyleFill);
		result.AddItem (Translations.GetString ("Normal and Outline"), Pinta.Resources.Icons.FillStyleOutlineFill);
		result.AddItem (Translations.GetString ("Outline"), Pinta.Resources.Icons.FillStyleOutline);
		result.AddItem (Translations.GetString ("Fill Background"), Pinta.Resources.Icons.FillStyleBackground);

		result.SelectedIndex = Settings.GetSetting (SettingNames.TEXT_STYLE, 0);

		result.SelectedItemChanged += (_, _) => {
			UpdateVisibility ();
			ChangeDrawing (Translations.GetString ("Change Text Style"), "style", drawing => drawing with { Style = Style });
		};

		return result;
	}

	private Gtk.SpinButton CreateOutlineWidthSpin ()
	{
		Gtk.SpinButton result = GtkExtensions.CreateToolBarSpinButton (
			1,
			TextDrawing.MAXIMUM_OUTLINE_WIDTH,
			1,
			Settings.GetSetting (SettingNames.TEXT_OUTLINE_WIDTH, 2));

		result.OnValueChanged += (_, _) =>
			ChangeDrawing (Translations.GetString ("Change Outline Width"), "outline", drawing => drawing with { OutlineWidth = result.GetValueAsInt () });

		return result;
	}

	/// <summary>
	/// Only shows the width of the outline if there is one.
	/// </summary>
	private void UpdateVisibility ()
	{
		bool hasOutline = Style is TextStyle.NormalAndOutline or TextStyle.Outline;

		OutlineWidthSpin.Visible = hasOutline;
		outline_label?.SetVisible (hasOutline);
		outline_separator?.SetVisible (hasOutline);
	}

	protected override void OnAntialiasingChanged ()
		=> ChangeDrawing (Translations.GetString ("Change Antialiasing"), "antialiasing", drawing => drawing with { UseAntialiasing = UseAntialiasing });

	protected override void OnBlendModeChanged ()
		=> ChangeDrawing (Translations.GetString ("Change Blend Mode"), "blending", drawing => drawing with { BlendMode = BlendMode });

	protected override void OnFillPatternChanged ()
		=> ChangeDrawing (Translations.GetString ("Change Fill"), "fill", drawing => drawing with { FillPattern = FillPattern });

	/// <summary>
	/// Creates the format for a new text from the values in the toolbar.
	/// </summary>
	private TextFormat CreateFormat ()
		=> new () {
			FontName = FontPicker.SelectedFont,
			FontSize = font_size,
			IsBold = BoldButton.Active,
			IsItalic = ItalicButton.Active,
			IsUnderlined = UnderlineButton.Active,
			IsStruckThrough = StrikethroughButton.Active,
			Color = palette.PrimaryColor,
		};

	/// <summary>
	/// Shows the format of the characters at the cursor in the toolbar.
	/// </summary>
	private void ShowFormat (TextFormat format)
	{
		if (is_updating_toolbar)
			return;

		is_updating_toolbar = true;

		try {
			FontPicker.SelectedFont = format.FontName;

			if (font_size != format.FontSize)
				SizeComboBox.ComboBox.GetEntry ().SetText (FormatSize (format.FontSize));

			BoldButton.Active = format.IsBold;
			ItalicButton.Active = format.IsItalic;
			UnderlineButton.Active = format.IsUnderlined;
			StrikethroughButton.Active = format.IsStruckThrough;
		} finally {
			is_updating_toolbar = false;
		}
	}

	/// <summary>
	/// Shows the values of a restored text in the toolbar.
	/// </summary>
	private void ShowInToolBar (TextDrawing drawing)
	{
		ShowFormat (engine.CurrentFormat);

		is_updating_toolbar = true;

		try {
			Gtk.ToggleButton alignment = drawing.Alignment switch {
				TextAlignment.Right => RightButton,
				TextAlignment.Center => CenterButton,
				_ => LeftButton,
			};
			alignment.Active = true;

			StyleDropDown.SelectedIndex = (int) drawing.Style;
			OutlineWidthSpin.Value = drawing.OutlineWidth;
			UseAntialiasing = drawing.UseAntialiasing;
			BlendMode = drawing.BlendMode;
			FillPattern = drawing.FillPattern;
		} finally {
			is_updating_toolbar = false;
		}
	}

	protected override void OnSaveSettings (ISettingsService settings)
	{
		base.OnSaveSettings (settings);

		if (font_picker is not null) {
			TextFormat font = new () { FontName = font_picker.SelectedFont, FontSize = font_size };
			settings.PutSetting (SettingNames.TEXT_FONT, font.CreateFontDescription ().ToString ()!);
		}

		if (bold_button is not null)
			settings.PutSetting (SettingNames.TEXT_BOLD, bold_button.Active);

		if (italic_button is not null)
			settings.PutSetting (SettingNames.TEXT_ITALIC, italic_button.Active);

		if (underline_button is not null)
			settings.PutSetting (SettingNames.TEXT_UNDERLINE, underline_button.Active);

		if (strikethrough_button is not null)
			settings.PutSetting (SettingNames.TEXT_STRIKETHROUGH, strikethrough_button.Active);

		if (left_button is not null)
			settings.PutSetting (SettingNames.TEXT_ALIGNMENT, (int) Alignment);

		if (style_drop_down is not null)
			settings.PutSetting (SettingNames.TEXT_STYLE, style_drop_down.SelectedIndex);

		if (outline_width_spin is not null)
			settings.PutSetting (SettingNames.TEXT_OUTLINE_WIDTH, outline_width_spin.GetValueAsInt ());
	}

	#endregion
}
