using System;
using Pinta.Core;
using Pinta.Resources;

namespace Pinta.Docking;

/// <summary>
/// A small window with a title bar that is shown on top of the image, e.g. the window with the tools.
/// It is a part of the main window, because applications can't choose the position of real windows with Wayland.
/// </summary>
public sealed class FloatingWindow : Gtk.Box
{
	/// <summary>
	/// Identifies the window in the settings.
	/// </summary>
	public string UniqueName { get; }

	/// <summary>
	/// Whether the user can change the size. Otherwise, the size is determined by the content.
	/// </summary>
	public bool IsResizable { get; }

	/// <summary>
	/// Computes the placement that is used until the user moves the window, for the given size of the workspace.
	/// </summary>
	public Func<Size, WindowPlacement> DefaultPlacement { get; }

	/// <summary>
	/// The part of the window that can be dragged to move the window.
	/// </summary>
	internal Gtk.Widget TitleArea { get; }

	/// <summary>
	/// The user has clicked the close button.
	/// </summary>
	public event EventHandler? CloseClicked;

	public FloatingWindow (
		string uniqueName,
		string title,
		Gtk.Widget content,
		bool isResizable,
		Func<Size, WindowPlacement> defaultPlacement)
	{
		Gtk.Label titleLabel = Gtk.Label.New (title);
		titleLabel.Ellipsize = Pango.EllipsizeMode.End;
		titleLabel.Hexpand = true;
		titleLabel.Xalign = 0;

		Gtk.Button closeButton = Gtk.Button.NewFromIconName (StandardIcons.WindowClose);
		closeButton.TooltipText = Translations.GetString ("Close");
		closeButton.Valign = Gtk.Align.Center;
		closeButton.CanFocus = false;
		closeButton.OnClicked += (_, _) => CloseClicked?.Invoke (this, EventArgs.Empty);

		Gtk.Box titleBar = GtkExtensions.BoxHorizontal ([titleLabel, closeButton]);
		titleBar.AddCssClass (Styles.FloatingWindowTitle);

		content.Vexpand = true;

		// --- Initialization (Gtk.Widget)

		AddCssClass (Styles.FloatingWindow);
		Overflow = Gtk.Overflow.Hidden;

		// The position is always measured from the left or right side, regardless of the language.
		SetDirection (Gtk.TextDirection.Ltr);

		// --- Initialization (Gtk.Box)

		SetOrientation (Gtk.Orientation.Vertical);
		Append (titleBar);
		Append (content);

		// --- References to keep

		UniqueName = uniqueName;
		IsResizable = isResizable;
		DefaultPlacement = defaultPlacement;
		TitleArea = titleLabel;
	}

	/// <summary>
	/// Adds a row for buttons to the lower end of the window.
	/// </summary>
	public Gtk.Box AddToolBar ()
	{
		Gtk.Box toolbar = GtkExtensions.CreateToolBar ();
		toolbar.AddCssClass (Styles.FloatingWindowToolBar);
		Append (toolbar);
		return toolbar;
	}

	/// <summary>
	/// The size that the content requires. This is only available as long as the window is visible.
	/// </summary>
	public Size GetNaturalSize ()
	{
		GetPreferredSize (out _, out Gtk.Requisition size);

		// The margins contain the position of the window.
		return new (
			size.Width - MarginStart - MarginEnd,
			size.Height - MarginTop - MarginBottom);
	}
}
