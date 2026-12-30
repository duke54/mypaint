using System;
using System.Collections.Immutable;
using Cairo;
using Pinta.Core;

namespace Pinta.Gui.Widgets;

/// <summary>
/// A label, a bar with the possible colors, and a field for the number of one part of a color.
/// </summary>
internal sealed class ColorSlider : Gtk.Box
{
	private const int BAR_HEIGHT = 12;
	private const int MARKER_SIZE = 4;
	private const int LABEL_WIDTH = 14;

	private readonly int maximum;
	private readonly Gtk.DrawingArea bar;
	private readonly Gtk.Entry number;
	private readonly Gtk.EventControllerFocus number_focus;

	private ImmutableArray<Color> colors = [new Color (0, 0, 0), new Color (1, 1, 1)];
	private double current_value;
	private double drag_start;
	private bool is_updating;

	/// <summary>
	/// The user has changed the value. It can still change until <see cref="EditingFinished"/>.
	/// </summary>
	public event EventHandler? ValueChanged;
	public event EventHandler? EditingFinished;

	/// <param name="maximum">The largest number in the text field. The smallest number is 0.</param>
	public ColorSlider (string label, string tooltip, int maximum)
	{
		this.maximum = maximum;

		Gtk.Label labelWidget = Gtk.Label.New (label);
		labelWidget.WidthRequest = LABEL_WIDTH;
		labelWidget.Xalign = 0;

		bar = new Gtk.DrawingArea {
			HeightRequest = BAR_HEIGHT + 2 * MARKER_SIZE,
			WidthRequest = 76,
			Hexpand = true,
			Valign = Gtk.Align.Center,
		};
		bar.SetDrawFunc ((_, context, width, height) => DrawBar (context, width, height));

		Gtk.GestureDrag gesture = Gtk.GestureDrag.New ();
		gesture.OnDragBegin += (_, args) => {
			drag_start = args.StartX;
			SelectValueAt (drag_start);
			gesture.SetState (Gtk.EventSequenceState.Claimed);
		};
		gesture.OnDragUpdate += (_, args) => SelectValueAt (drag_start + args.OffsetX);
		gesture.OnDragEnd += (_, _) => EditingFinished?.Invoke (this, EventArgs.Empty);
		bar.AddController (gesture);

		Gtk.EventControllerScroll scroll = Gtk.EventControllerScroll.New (Gtk.EventControllerScrollFlags.Vertical | Gtk.EventControllerScrollFlags.Discrete);
		scroll.OnScroll += (_, args) => {
			ChangeValue ((Math.Round (current_value * this.maximum) - Math.Sign (args.Dy)) / this.maximum);
			return true;
		};
		bar.AddController (scroll);

		number = new Gtk.Entry {
			WidthChars = 4,
			MaxWidthChars = 4,
			MaxLength = 3,
			InputPurpose = Gtk.InputPurpose.Digits,
			Valign = Gtk.Align.Center,
		};
		number.SetAlignment (1);
		number.OnChanged += (_, _) => ReadNumber ();
		number.OnActivate += (_, _) => ColorPanelFocus.ReturnToCanvas ();

		number_focus = Gtk.EventControllerFocus.New ();
		number_focus.OnLeave += (_, _) => {
			ShowNumber ();
			EditingFinished?.Invoke (this, EventArgs.Empty);
		};
		number.AddController (number_focus);

		Gtk.Box stepButtons = GtkExtensions.BoxVertical ([
			CreateStepButton (Resources.StandardIcons.PanUp, 1),
			CreateStepButton (Resources.StandardIcons.PanDown, -1)]);
		stepButtons.Homogeneous = true;

		Gtk.Box numberBox = GtkExtensions.BoxHorizontal ([number, stepButtons]);
		numberBox.AddCssClass (Resources.Styles.NumberField);
		numberBox.Valign = Gtk.Align.Center;

		TooltipText = tooltip;
		Spacing = 2;
		SetOrientation (Gtk.Orientation.Horizontal);
		Append (labelWidget);
		Append (bar);
		Append (numberBox);

		ShowNumber ();
	}

	private Gtk.Button CreateStepButton (string icon, int step)
	{
		Gtk.Button result = Gtk.Button.NewFromIconName (icon);
		result.CanFocus = false;
		result.OnClicked += (_, _) => {
			ChangeValue ((Math.Round (current_value * maximum) + step) / maximum);
			EditingFinished?.Invoke (this, EventArgs.Empty);
		};
		return result;
	}

	/// <summary>
	/// 0 to 1
	/// </summary>
	public double Value => current_value;

	/// <summary>
	/// Updates the display without an event.
	/// </summary>
	/// <param name="value">0 to 1</param>
	/// <param name="colors">The colors of the bar, with equal distances</param>
	public void SetValue (double value, ImmutableArray<Color> colors)
	{
		current_value = value;
		this.colors = colors;

		// The text must not be replaced while it is edited.
		if (!number_focus.ContainsFocus)
			ShowNumber ();

		bar.QueueDraw ();
	}

	private void ShowNumber ()
	{
		is_updating = true;
		number.SetText (((int) Math.Round (current_value * maximum)).ToString ());
		is_updating = false;
	}

	private void ReadNumber ()
	{
		if (!is_updating && int.TryParse (number.GetText (), out int entered))
			ChangeValue (entered / (double) maximum);
	}

	private void SelectValueAt (double x)
	{
		int width = Math.Max (1, bar.GetWidth () - 2 * MARKER_SIZE);
		ChangeValue ((x - MARKER_SIZE) / width);
	}

	private void ChangeValue (double value)
	{
		double limited = Math.Clamp (value, 0, 1);

		if (current_value == limited)
			return;

		current_value = limited;
		ValueChanged?.Invoke (this, EventArgs.Empty);
	}

	private void DrawBar (Context g, int width, int height)
	{
		RectangleD area = new (
			MARKER_SIZE,
			(height - BAR_HEIGHT) / 2,
			Math.Max (1, width - 2 * MARKER_SIZE),
			BAR_HEIGHT);

		ColorDrawing.FillWithCheckers (g, area);

		using LinearGradient gradient = new (area.X, 0, area.X + area.Width, 0);

		for (int i = 0; i < colors.Length; i++)
			gradient.AddColorStop (i / (colors.Length - 1.0), colors[i]);

		g.Rectangle (area);
		g.SetSource (gradient);
		g.Fill ();

		DrawMarker (g, new PointD (area.X + current_value * area.Width, area.Y + BAR_HEIGHT - MARKER_SIZE));
	}

	/// <summary>
	/// Draws a triangle at the lower edge of the bar.
	/// </summary>
	private static void DrawMarker (Context g, PointD top)
	{
		const double HEIGHT = 1.8 * MARKER_SIZE;

		g.MoveTo (top.X, top.Y);
		g.LineTo (top.X + MARKER_SIZE - 0.5, top.Y + HEIGHT);
		g.LineTo (top.X - MARKER_SIZE + 0.5, top.Y + HEIGHT);
		g.ClosePath ();
		g.LineJoin = LineJoin.Round;
		g.SetSourceColor (new Color (1, 1, 1));
		g.LineWidth = 2.5;
		g.StrokePreserve ();
		g.SetSourceColor (new Color (0, 0, 0));
		g.Fill ();
	}
}
