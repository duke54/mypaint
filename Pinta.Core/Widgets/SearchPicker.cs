using System;
using System.Collections.Generic;
using System.Linq;

namespace Pinta.Core;

/// <summary>
/// A drop-down list with many entries, which can be searched.
/// </summary>
public sealed class SearchPicker : Gtk.MenuButton
{
	private const int LIST_WIDTH = 380;
	private const int LIST_HEIGHT = 320;

	private readonly IReadOnlyList<string> items;
	private readonly string placeholder;
	private readonly Gtk.Popover popover;
	private readonly Gtk.Label selected_label;
	private readonly Gtk.SearchEntry search_entry;
	private readonly Gtk.ListView list_view;

	private IReadOnlyList<string> shown_items = [];
	private string selected_item = string.Empty;

	/// <param name="placeholder">The text of the button if no item is selected</param>
	public SearchPicker (IReadOnlyList<string> items, string placeholder)
	{
		this.items = items;
		this.placeholder = placeholder;

		selected_label = Gtk.Label.New (placeholder);
		selected_label.Ellipsize = Pango.EllipsizeMode.End;
		selected_label.Xalign = 0;
		selected_label.Hexpand = true;

		Gtk.SignalListItemFactory factory = Gtk.SignalListItemFactory.New ();
		factory.OnSetup += (_, args) => {
			Gtk.Label label = Gtk.Label.New (string.Empty);
			label.Xalign = 0;
			label.Ellipsize = Pango.EllipsizeMode.End;
			((Gtk.ListItem) args.Object).SetChild (label);
		};
		factory.OnBind += (_, args) => {
			Gtk.ListItem item = (Gtk.ListItem) args.Object;
			((Gtk.Label) item.GetChild ()!).SetText (((Gtk.StringObject) item.GetItem ()!).GetString ());
		};

		list_view = Gtk.ListView.New (null, factory);
		list_view.SingleClickActivate = true;
		list_view.OnActivate += (_, args) => Choose ((int) args.Position);

		Gtk.ScrolledWindow scroll = Gtk.ScrolledWindow.New ();
		scroll.HscrollbarPolicy = Gtk.PolicyType.Never;
		scroll.SetSizeRequest (LIST_WIDTH, LIST_HEIGHT);
		scroll.SetChild (list_view);

		search_entry = Gtk.SearchEntry.New ();
		search_entry.PlaceholderText = Translations.GetString ("Search");
		search_entry.OnSearchChanged += (_, _) => ShowItems ();
		search_entry.OnActivate += (_, _) => Choose (0);

		Gtk.Box content = Gtk.Box.New (Gtk.Orientation.Vertical, 6);
		content.SetAllMargins (6);
		content.Append (search_entry);
		content.Append (scroll);
		search_entry.SetKeyCaptureWidget (content);

		popover = Gtk.Popover.New ();
		popover.SetChild (content);
		popover.OnShow += (_, _) => {
			search_entry.SetText (string.Empty);
			ShowItems ();
			search_entry.GrabFocus ();
		};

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
	}

	public event EventHandler? SelectedItemChanged;

	/// <summary>
	/// The selected text, or an empty one. It doesn't have to be a part of the list.
	/// </summary>
	public string SelectedItem {
		get => selected_item;
		set {
			if (selected_item == value)
				return;

			selected_item = value;
			selected_label.SetText (value.Length > 0 ? value : placeholder);
			SelectedItemChanged?.Invoke (this, EventArgs.Empty);
		}
	}

	private void ShowItems ()
	{
		string[] words = search_entry.GetText ().Split (' ', StringSplitOptions.RemoveEmptyEntries);
		shown_items = [.. items.Where (item => words.All (word => item.Contains (word, StringComparison.CurrentCultureIgnoreCase)))];
		list_view.SetModel (Gtk.NoSelection.New (Gtk.StringList.New ([.. shown_items])));
	}

	private void Choose (int index)
	{
		if (index >= shown_items.Count)
			return;

		SelectedItem = shown_items[index];
		popover.Popdown ();
	}
}
