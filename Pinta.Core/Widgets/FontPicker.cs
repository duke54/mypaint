using System;
using System.Collections.Generic;
using System.Linq;

namespace Pinta.Core;

/// <summary>
/// A drop-down list with all fonts, in which each name is written in its own font.
/// </summary>
public sealed class FontPicker : Gtk.MenuButton
{
	private const int LIST_WIDTH = 300;
	private const int LIST_HEIGHT = 420;
	private const double LIST_FONT_SIZE = 13;

	private static readonly Lazy<IReadOnlyList<string>> all_fonts = new (LoadFonts);

	private readonly Gtk.Popover popover;
	private readonly Gtk.Label selected_label;
	private readonly Gtk.SearchEntry search_entry;
	private readonly Gtk.ListView list_view;

	private Gtk.SingleSelection? selection;
	private IReadOnlyList<string> shown_fonts = [];
	private string selected_font;
	private bool is_previewing;
	private bool is_updating;

	/// <param name="selectedFont">See <see cref="TextFormat.FontName"/>.</param>
	public FontPicker (string selectedFont)
	{
		selected_font = selectedFont;

		selected_label = Gtk.Label.New (string.Empty);
		selected_label.WidthChars = 16;
		selected_label.MaxWidthChars = 16;
		selected_label.Ellipsize = Pango.EllipsizeMode.End;
		selected_label.Xalign = 0;

		Gtk.SignalListItemFactory factory = Gtk.SignalListItemFactory.New ();
		factory.OnSetup += HandleRowSetup;
		factory.OnBind += HandleRowBind;

		list_view = Gtk.ListView.New (null, factory);
		list_view.SingleClickActivate = true;
		list_view.OnActivate += (_, args) => ChooseFont (shown_fonts[(int) args.Position]);

		Gtk.ScrolledWindow scroll = Gtk.ScrolledWindow.New ();
		scroll.HscrollbarPolicy = Gtk.PolicyType.Never;
		scroll.SetSizeRequest (LIST_WIDTH, LIST_HEIGHT);
		scroll.SetChild (list_view);

		search_entry = Gtk.SearchEntry.New ();
		search_entry.PlaceholderText = Translations.GetString ("Search fonts");
		search_entry.OnSearchChanged += (_, _) => ShowFonts ();
		search_entry.OnActivate += (_, _) => ChooseFirstFont ();

		Gtk.Button styles = Gtk.Button.NewWithLabel (Translations.GetString ("More Styles..."));
		styles.TooltipText = Translations.GetString ("Choose a font with a special style, such as light or condensed");
		styles.OnClicked += (_, _) => ChooseStyle ();

		Gtk.Box content = Gtk.Box.New (Gtk.Orientation.Vertical, 6);
		content.SetAllMargins (6);
		content.Append (search_entry);
		content.Append (scroll);
		content.Append (styles);

		// The search begins as soon as something is typed.
		search_entry.SetKeyCaptureWidget (content);

		popover = Gtk.Popover.New ();
		popover.SetChild (content);
		popover.OnShow += (_, _) => HandleOpened ();
		popover.OnClosed += (_, _) => HandleClosed ();

		Gtk.EventControllerKey keys = Gtk.EventControllerKey.New ();
		keys.PropagationPhase = Gtk.PropagationPhase.Capture;
		keys.OnKeyPressed += (_, args) => {
			// Otherwise, the search entry uses the Escape key.
			if (args.Keyval != Gdk.Constants.KEY_Escape)
				return false;
			popover.Popdown ();
			return true;
		};
		content.AddController (keys);

		AlwaysShowArrow = true;
		SetChild (selected_label);
		SetPopover (popover);

		UpdateLabel ();
	}

	public event EventHandler? SelectedFontChanged;

	/// <summary>
	/// A font is highlighted in the list, but it is not chosen yet. The argument is null if the preview ends.
	/// </summary>
	public event Action<string?>? PreviewChanged;

	/// <summary>
	/// The name of the font. See <see cref="TextFormat.FontName"/>.
	/// </summary>
	public string SelectedFont {
		get => selected_font;
		set {
			if (selected_font == value)
				return;

			selected_font = value;
			UpdateLabel ();
			SelectedFontChanged?.Invoke (this, EventArgs.Empty);
		}
	}

	private void UpdateLabel ()
	{
		selected_label.SetText (GetDisplayName (selected_font));
		TooltipText = GetDisplayName (selected_font);
	}

	/// <summary>
	/// Pango adds a comma to names that could also be the description of a style.
	/// </summary>
	private static string GetDisplayName (string fontName)
		=> fontName.TrimEnd (',');

	private static IReadOnlyList<string> LoadFonts ()
	{
		Gio.ListModel families = (Gio.ListModel) PangoCairo.Functions.FontMapGetDefault ();
		List<string> result = [];

		for (uint i = 0; i < families.GetNItems (); i++) {

			if (families.GetObject (i) is not Pango.FontFamily family)
				continue;

			Pango.FontDescription description = Pango.FontDescription.New ();
			description.SetFamily (family.GetName ());

			if (description.ToString () is string name)
				result.Add (name);
		}

		result.Sort (StringComparer.CurrentCultureIgnoreCase);

		return result;
	}

	#region List

	private void ShowFonts ()
	{
		string filter = search_entry.GetText ().Trim ();

		shown_fonts = [.. all_fonts.Value.Where (name => name.Contains (filter, StringComparison.CurrentCultureIgnoreCase))];

		is_updating = true;

		Gtk.SingleSelection newSelection = Gtk.SingleSelection.New (Gtk.StringList.New ([.. shown_fonts]));
		newSelection.Autoselect = false;
		newSelection.CanUnselect = true;

		int index = GetSelectedIndex ();
		newSelection.Selected = index < 0 ? Gtk.Constants.INVALID_LIST_POSITION : (uint) index;
		newSelection.OnSelectionChanged += HandleSelectionChanged;

		selection = newSelection;
		list_view.SetModel (newSelection);

		is_updating = false;
	}

	private int GetSelectedIndex ()
	{
		for (int i = 0; i < shown_fonts.Count; i++)
			if (shown_fonts[i] == selected_font)
				return i;

		return -1;
	}

	private void HandleOpened ()
	{
		search_entry.SetText (string.Empty);
		ShowFonts ();

		// The list only has a size after it has been shown.
		GLib.Functions.IdleAdd (GLib.Constants.PRIORITY_DEFAULT_IDLE, () => {

			int index = GetSelectedIndex ();

			if (index >= 0)
				list_view.ScrollTo ((uint) index, Gtk.ListScrollFlags.None, null);

			return false;
		});
	}

	private void HandleClosed ()
	{
		EndPreview ();
		ToolBarDropDownButton.FocusCanvas ();
	}

	private void HandleSelectionChanged (Gtk.SelectionModel sender, EventArgs e)
	{
		if (is_updating || selection is null || selection.Selected >= shown_fonts.Count)
			return;

		is_previewing = true;
		PreviewChanged?.Invoke (shown_fonts[(int) selection.Selected]);
	}

	private void EndPreview ()
	{
		if (!is_previewing)
			return;

		is_previewing = false;
		PreviewChanged?.Invoke (null);
	}

	private void ChooseFirstFont ()
	{
		if (shown_fonts.Count > 0)
			ChooseFont (shown_fonts[0]);
	}

	private void ChooseFont (string name)
	{
		EndPreview ();
		SelectedFont = name;
		popover.Popdown ();
	}

	private static void HandleRowSetup (Gtk.SignalListItemFactory factory, Gtk.SignalListItemFactory.SetupSignalArgs args)
	{
		Gtk.Label label = Gtk.Label.New (string.Empty);
		label.Xalign = 0;
		label.Ellipsize = Pango.EllipsizeMode.End;

		// Some fonts are much higher than others.
		label.HeightRequest = 30;

		((Gtk.ListItem) args.Object).SetChild (label);
	}

	private static void HandleRowBind (Gtk.SignalListItemFactory factory, Gtk.SignalListItemFactory.BindSignalArgs args)
	{
		Gtk.ListItem item = (Gtk.ListItem) args.Object;
		Gtk.Label label = (Gtk.Label) item.GetChild ()!;
		string name = ((Gtk.StringObject) item.GetItem ()!).GetString ();

		static string Escape (string text) => System.Security.SecurityElement.Escape (text)!;

		TextFormat format = new () { FontName = name, FontSize = LIST_FONT_SIZE };
		label.SetMarkup ($"<span font_desc=\"{Escape (format.CreateFontDescription ().ToString ()!)}\">{Escape (GetDisplayName (name))}</span>");

		// The characters of some fonts are symbols.
		label.TooltipText = GetDisplayName (name);
	}

	#endregion

	private async void ChooseStyle ()
	{
		popover.Popdown ();

		Gtk.FontDialog dialog = Gtk.FontDialog.New ();
		dialog.Modal = true;
		dialog.Title = Translations.GetString ("Font");

		Pango.FontFace? face;

		try {
			face = await dialog.ChooseFaceAsync ((Gtk.Window) GetRoot ()!, null!);
		} catch (GLib.GException) {
			// The dialog was closed.
			return;
		}

		if (face?.Describe () is Pango.FontDescription description && description.ToString () is string name)
			SelectedFont = name;
	}
}
