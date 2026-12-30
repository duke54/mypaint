using System;
using System.Collections.Generic;
using System.Linq;
using Cairo;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// The toolbar item for choosing a shape. It opens a window with the shapes of all categories.
/// </summary>
public sealed class ShapePicker : Gtk.MenuButton
{
	private const int COLUMNS = 8;
	private const int PREVIEW_SIZE = 28;
	private const double PREVIEW_LINE_WIDTH = 1.5;

	private readonly ShapeCatalog catalog;
	private readonly Gtk.Popover popover;
	private readonly Gtk.DrawingArea selected_preview;

	private ShapeDefinition selected_shape;

	public ShapePicker (ShapeCatalog catalog, ShapeDefinition selectedShape)
	{
		this.catalog = catalog;
		selected_shape = selectedShape;

		selected_preview = CreatePreview (() => SelectedShape, 20);

		popover = Gtk.Popover.New ();

		AlwaysShowArrow = true;
		SetChild (selected_preview);
		SetPopover (popover);

		TooltipText = selectedShape.Name;

		UpdateShapes ();
	}

	public event EventHandler? SelectedShapeChanged;

	/// <summary>
	/// The user wants to add files with custom shapes.
	/// </summary>
	public event EventHandler? ImportRequested;

	public ShapeDefinition SelectedShape {
		get => selected_shape;
		set {
			if (selected_shape == value)
				return;

			selected_shape = value;
			TooltipText = value.Name;
			selected_preview.QueueDraw ();
			SelectedShapeChanged?.Invoke (this, EventArgs.Empty);
		}
	}

	/// <summary>
	/// Selects a shape before or after the selected shape.
	/// </summary>
	public void SelectNext (int step)
	{
		int count = catalog.Shapes.Length;
		int index = catalog.Shapes.IndexOf (selected_shape);
		SelectedShape = catalog.Shapes[((index + step) % count + count) % count];
	}

	/// <summary>
	/// Shows the current content of the catalog.
	/// </summary>
	public void UpdateShapes ()
	{
		Gtk.Box content = Gtk.Box.New (Gtk.Orientation.Vertical, 6);
		content.SetAllMargins (6);

		foreach (IGrouping<ShapeCategory, ShapeDefinition> category in catalog.Shapes.GroupBy (shape => shape.Category)) {
			content.Append (CreateHeading (GetCategoryName (category.Key)));
			content.Append (CreateGrid (category));
		}

		Gtk.Button import = Gtk.Button.NewWithLabel (Translations.GetString ("Add Custom Shapes..."));
		import.TooltipText = Translations.GetString ("Adds shape files (.xaml) that were made for Paint.NET");
		import.OnClicked += (_, _) => {
			popover.Popdown ();
			ImportRequested?.Invoke (this, EventArgs.Empty);
		};
		content.Append (import);

		Gtk.ScrolledWindow scroll = Gtk.ScrolledWindow.New ();
		scroll.HscrollbarPolicy = Gtk.PolicyType.Never;
		scroll.PropagateNaturalHeight = true;
		scroll.MaxContentHeight = 560;
		scroll.SetChild (content);

		popover.SetChild (scroll);
	}

	private static Gtk.Label CreateHeading (string text)
	{
		Gtk.Label result = Gtk.Label.New (text);
		result.Halign = Gtk.Align.Start;
		result.AddCssClass (AdwaitaStyles.Heading);
		return result;
	}

	private Gtk.Grid CreateGrid (IEnumerable<ShapeDefinition> shapes)
	{
		Gtk.Grid grid = Gtk.Grid.New ();
		int index = 0;

		foreach (ShapeDefinition shape in shapes) {

			Gtk.Button button = Gtk.Button.New ();
			button.AddCssClass (AdwaitaStyles.Flat);
			button.TooltipText = shape.Name;
			button.SetChild (CreatePreview (() => shape, PREVIEW_SIZE));
			button.OnClicked += (_, _) => {
				popover.Popdown ();
				SelectedShape = shape;
				ToolBarDropDownButton.FocusCanvas ();
			};

			grid.Attach (button, index % COLUMNS, index / COLUMNS, 1, 1);
			index++;
		}

		return grid;
	}

	private static Gtk.DrawingArea CreatePreview (Func<ShapeDefinition> getShape, int size)
	{
		Gtk.DrawingArea area = Gtk.DrawingArea.New ();
		area.ContentWidth = size;
		area.ContentHeight = size;
		area.Halign = Gtk.Align.Center;
		area.Valign = Gtk.Align.Center;

		area.SetDrawFunc ((_, g, width, height) => {
			area.GetStyleContext ().GetColor (out Gdk.RGBA color);
			g.SetSourceRgba (color.Red, color.Green, color.Blue, color.Alpha);
			DrawPreview (g, getShape (), width, height);
		});

		return area;
	}

	private static void DrawPreview (Context g, ShapeDefinition shape, int width, int height)
	{
		double availableWidth = width - 2 * PREVIEW_LINE_WIDTH;
		double availableHeight = height - 2 * PREVIEW_LINE_WIDTH;

		// Very long shapes would only be visible as a line.
		double ratio = Math.Clamp (shape.AspectRatio, 0.2, 5);
		double shapeWidth = Math.Min (availableWidth, availableHeight * ratio);
		double shapeHeight = shapeWidth / ratio;

		g.Translate ((width - shapeWidth) / 2, (height - shapeHeight) / 2);
		g.LineWidth = PREVIEW_LINE_WIDTH;
		g.LineJoin = LineJoin.Round;

		shape.CreatePath (shapeWidth, shapeHeight, shapeWidth / 5).AppendTo (g);
		g.Stroke ();
	}

	private static string GetCategoryName (ShapeCategory category) => category switch {
		ShapeCategory.Basic => Translations.GetString ("Basic"),
		ShapeCategory.PolygonsAndStars => Translations.GetString ("Polygons and Stars"),
		ShapeCategory.Arrows => Translations.GetString ("Arrows"),
		ShapeCategory.Callouts => Translations.GetString ("Callouts"),
		ShapeCategory.Symbols => Translations.GetString ("Symbols"),
		ShapeCategory.Custom => Translations.GetString ("Custom"),
		_ => throw new ArgumentOutOfRangeException (nameof (category)),
	};
}
