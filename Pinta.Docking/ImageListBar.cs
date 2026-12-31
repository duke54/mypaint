using System;
using System.Collections.Generic;
using System.Linq;
using Cairo;
using Pinta.Core;
using Pinta.Resources;

namespace Pinta.Docking;

/// <summary>
/// A row with small pictures of the open images, which are used to change to another image.
/// </summary>
public sealed class ImageListBar : Gtk.Box
{
	private readonly DockNotebook notebook;
	private readonly Gtk.Box item_box;
	private readonly Gtk.ScrolledWindow scrolled_window;
	private readonly Gtk.MenuButton list_button;
	private readonly Dictionary<IDockNotebookItem, ImageListItem> widgets = [];

	/// <param name="listMenu">The menu at the end of the row, which contains the names of all images.</param>
	/// <param name="itemMenu">The menu for a click with the right mouse button. Its commands use the active image.</param>
	public ImageListBar (DockNotebook notebook, Gio.MenuModel listMenu, Gio.MenuModel itemMenu)
	{
		Gtk.Box itemBox = Gtk.Box.New (Gtk.Orientation.Horizontal, 2);

		// The scroll bar would cover the images. The mouse wheel and the list button are used instead.
		Gtk.ScrolledWindow scrolledWindow = new () {
			Child = itemBox,
			HscrollbarPolicy = Gtk.PolicyType.External,
			VscrollbarPolicy = Gtk.PolicyType.Never,
			Hexpand = true,
		};

		Gtk.EventControllerScroll scrollController = Gtk.EventControllerScroll.New (Gtk.EventControllerScrollFlags.BothAxes);
		scrollController.SetPropagationPhase (Gtk.PropagationPhase.Capture);
		scrollController.OnScroll += (_, args) => {
			Gtk.Adjustment adjustment = scrolledWindow.Hadjustment!;
			adjustment.Value += (args.Dx + args.Dy) * ImageListItem.THUMBNAIL_WIDTH;
			return true;
		};
		scrolledWindow.AddController (scrollController);

		Gtk.MenuButton listButton = new () {
			MenuModel = listMenu,
			IconName = StandardIcons.PanDown,
			TooltipText = Translations.GetString ("Show Image List"),
			Valign = Gtk.Align.Center,
			Visible = false,
		};
		listButton.AddCssClass (AdwaitaStyles.Flat);

		// --- Initialization (Gtk.Widget)

		AddCssClass (Styles.ImageList);
		Hexpand = true;

		// --- Initialization (Gtk.Box)

		SetOrientation (Gtk.Orientation.Horizontal);
		Append (scrolledWindow);
		Append (listButton);

		// --- References to keep

		this.notebook = notebook;
		item_box = itemBox;
		scrolled_window = scrolledWindow;
		list_button = listButton;

		// --- Further initialization

		notebook.TabAdded += (_, args) => {
			if (args.Item is not IDockNotebookItem item)
				return;

			ImageListItem widget = new (item, notebook, itemMenu);
			widget.Dragged += HandleDragged;
			widgets.Add (item, widget);
			item_box.Append (widget);
			UpdateItems ();
		};

		notebook.TabRemoved += (_, args) => {
			if (args.Item is not IDockNotebookItem item || !widgets.Remove (item, out ImageListItem? widget))
				return;

			widget.DisconnectHandlers ();
			item_box.Remove (widget);
			UpdateItems ();
		};

		notebook.TabReordered += (_, _) => UpdateItems ();
		notebook.ActiveTabChanged += (_, _) => UpdateItems ();
	}

	private void UpdateItems ()
	{
		Gtk.Widget? previous = null;

		foreach (var (_, widget) in widgets.OrderBy (pair => notebook.GetPosition (pair.Key))) {
			item_box.ReorderChildAfter (widget, previous);
			previous = widget;
		}

		IDockNotebookItem? activeItem = notebook.ActiveItem;

		foreach (var (item, widget) in widgets)
			widget.IsActive = item == activeItem;

		list_button.Visible = widgets.Count > 0;

		if (activeItem is not null && widgets.TryGetValue (activeItem, out ImageListItem? activeWidget))
			ScrollTo (activeWidget);
	}

	/// <summary>
	/// The position of a new item is only known after the next layout.
	/// </summary>
	private void ScrollTo (ImageListItem widget)
	{
		GLib.Functions.IdleAdd (GLib.Constants.PRIORITY_LOW, () => {
			if (widget.GetParent () is null)
				return false;

			widget.TranslateCoordinates (item_box, PointD.Zero, out PointD position);
			scrolled_window.Hadjustment!.ClampPage (position.X, position.X + widget.GetWidth ());
			return false;
		});
	}

	/// <summary>
	/// Moves the image to the place of the image below the mouse pointer.
	/// </summary>
	private void HandleDragged (object? sender, double position)
	{
		ImageListItem dragged = (ImageListItem) sender!;
		dragged.TranslateCoordinates (item_box, new PointD (position, 0), out PointD pointer);

		foreach (var (item, widget) in widgets) {

			if (widget == dragged)
				continue;

			widget.TranslateCoordinates (item_box, PointD.Zero, out PointD start);

			// An image with a different width must not be moved back immediately.
			double overlap = Math.Max (0, widget.GetWidth () - dragged.GetWidth ());
			int target = notebook.GetPosition (item);
			bool movesRight = target > notebook.GetPosition (dragged.Item);
			double left = movesRight ? start.X + overlap : start.X;
			double right = movesRight ? start.X + widget.GetWidth () : start.X + widget.GetWidth () - overlap;

			if (pointer.X < left || pointer.X > right)
				continue;

			notebook.MoveTab (dragged.Item, target);
			return;
		}
	}
}

/// <summary>
/// The small picture of one image in the <see cref="ImageListBar"/>.
/// </summary>
internal sealed class ImageListItem : Gtk.Overlay
{
	internal const int THUMBNAIL_WIDTH = 68;
	private const int THUMBNAIL_HEIGHT = 44;
	private const int DRAG_THRESHOLD = 6;

	/// <summary>
	/// Large images need some time for a new picture, so it isn't updated for every change.
	/// </summary>
	private const uint UPDATE_DELAY = 300; // Milliseconds

	private readonly Gtk.DrawingArea picture;
	private readonly Gtk.Label modified_label;
	private readonly Gtk.Button close_button;

	private ImageSurface? thumbnail;
	private uint update_id = 0;

	internal IDockNotebookItem Item { get; }

	/// <summary>
	/// The user drags the picture. The value is the horizontal position of the mouse pointer in this widget.
	/// </summary>
	internal event EventHandler<double>? Dragged;

	internal ImageListItem (IDockNotebookItem item, DockNotebook notebook, Gio.MenuModel menu)
	{
		Gtk.DrawingArea pictureArea = new () {
			WidthRequest = THUMBNAIL_WIDTH,
			HeightRequest = THUMBNAIL_HEIGHT,
		};
		pictureArea.SetDrawFunc ((_, context, width, height) => Draw (context, width, height));

		Gtk.Label modifiedLabel = Gtk.Label.New ("*");
		modifiedLabel.Halign = Gtk.Align.Start;
		modifiedLabel.Valign = Gtk.Align.Start;
		modifiedLabel.CanTarget = false;
		modifiedLabel.AddCssClass (Styles.ImageListModified);

		Gtk.Button closeButton = Gtk.Button.NewFromIconName (StandardIcons.WindowClose);
		closeButton.Halign = Gtk.Align.End;
		closeButton.Valign = Gtk.Align.Start;
		closeButton.CanFocus = false;
		closeButton.TooltipText = Translations.GetString ("Close");
		closeButton.OnClicked += (_, _) => notebook.RequestClose (item);

		Gtk.GestureClick clickGesture = Gtk.GestureClick.New ();
		clickGesture.SetButton (0); // All mouse buttons
		clickGesture.OnPressed += (_, args) => {
			switch (clickGesture.GetCurrentButton ()) {
				case Gdk.Constants.BUTTON_PRIMARY:
					notebook.ActiveItem = item;
					break;
				case Gdk.Constants.BUTTON_MIDDLE:
					notebook.RequestClose (item);
					break;
				case Gdk.Constants.BUTTON_SECONDARY:
					notebook.ActiveItem = item;
					ShowMenu (menu, args.X, args.Y);
					break;
			}
		};

		double dragStart = 0;
		Gtk.GestureDrag dragGesture = Gtk.GestureDrag.New ();
		dragGesture.OnDragBegin += (_, args) => dragStart = args.StartX;
		dragGesture.OnDragUpdate += (_, args) => {
			if (Math.Abs (args.OffsetX) > DRAG_THRESHOLD)
				Dragged?.Invoke (this, dragStart + args.OffsetX);
		};

		// --- Initialization (Gtk.Widget)

		AddCssClass (Styles.ImageListItem);
		AddController (clickGesture);
		AddController (dragGesture);

		// --- Initialization (Gtk.Overlay)

		SetChild (pictureArea);
		AddOverlay (modifiedLabel);
		AddOverlay (closeButton);

		// --- References to keep

		Item = item;
		picture = pictureArea;
		modified_label = modifiedLabel;
		close_button = closeButton;

		// --- Further initialization

		item.LabelChanged += HandleLabelChanged;
		item.ThumbnailChanged += HandleThumbnailChanged;
		HandleLabelChanged (this, EventArgs.Empty);
	}

	internal void DisconnectHandlers ()
	{
		Item.LabelChanged -= HandleLabelChanged;
		Item.ThumbnailChanged -= HandleThumbnailChanged;

		if (update_id > 0)
			GLib.Source.Remove (update_id);

		update_id = 0;
		thumbnail?.Dispose ();
		thumbnail = null;
	}

	internal bool IsActive {
		set {
			if (value)
				AddCssClass (Styles.Active);
			else
				RemoveCssClass (Styles.Active);

			close_button.Visible = value;
		}
	}

	private void HandleLabelChanged (object? sender, EventArgs e)
	{
		TooltipText = Item.Label;
		modified_label.Visible = Item.IsModified;
	}

	private void HandleThumbnailChanged (object? sender, EventArgs e)
	{
		if (update_id > 0)
			return;

		update_id = GLib.Functions.TimeoutAdd (GLib.Constants.PRIORITY_DEFAULT_IDLE, UPDATE_DELAY, () => {
			update_id = 0;
			thumbnail?.Dispose ();
			thumbnail = null;
			picture.QueueDraw ();
			return false;
		});
	}

	private void ShowMenu (Gio.MenuModel menu, double x, double y)
	{
		Gtk.PopoverMenu popover = Gtk.PopoverMenu.NewFromModel (menu);
		MenuIcons.Enable (popover);
		popover.SetParent (this);
		popover.SetPointingTo (new Gdk.Rectangle { X = (int) x, Y = (int) y, Width = 1, Height = 1 });
		popover.Popup ();
	}

	private void Draw (Context g, int width, int height)
	{
		int scale = GetScaleFactor ();

		thumbnail ??= Item.CreateThumbnail (new Size (width * scale, height * scale));

		double pictureWidth = thumbnail.Width / (double) scale;
		double pictureHeight = thumbnail.Height / (double) scale;

		g.Translate (Math.Floor ((width - pictureWidth) / 2), Math.Floor ((height - pictureHeight) / 2));
		g.Scale (1.0 / scale, 1.0 / scale);
		g.SetSourceSurface (thumbnail, 0, 0);
		g.Paint ();
	}
}
