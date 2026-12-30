using System;
using Pinta.Core;

namespace Pinta;

/// <summary>
/// The controls for the resolution and for the print size, which depends on the resolution.
/// </summary>
internal sealed class PrintSizeControls
{
	private static readonly LengthUnit[] units = [LengthUnit.Inch, LengthUnit.Centimeter];

	private readonly Gtk.SpinButton resolution_spinner;
	private readonly Gtk.ComboBoxText unit_combobox;
	private readonly Gtk.SpinButton width_spinner;
	private readonly Gtk.SpinButton height_spinner;
	private readonly Gtk.Label width_unit_label;
	private readonly Gtk.Label height_unit_label;

	private Size pixel_size;
	private ImageResolution resolution;
	private bool value_changing;

	public PrintSizeControls (ImageResolution resolution)
	{
		this.resolution = resolution;

		resolution_spinner = CreateSpinner (1);
		resolution_spinner.OnValueChanged += (_, _) => {
			if (value_changing) return;
			this.resolution = this.resolution with { Value = resolution_spinner.Value };
			UpdatePrintSize ();
		};

		unit_combobox = new Gtk.ComboBoxText ();
		unit_combobox.AppendText (Translations.GetString ("pixels/inch"));
		unit_combobox.AppendText (Translations.GetString ("pixels/cm"));
		unit_combobox.OnChanged += (_, _) => {
			if (value_changing) return;
			this.resolution = this.resolution.ConvertTo (units[unit_combobox.Active]);
			UpdateResolution ();
			UpdatePrintSize ();
		};

		width_spinner = CreateSpinner (0.1);
		width_spinner.OnValueChanged += (_, _) => {
			if (value_changing) return;
			PixelWidthChosen?.Invoke (GetPixels (width_spinner));
			UpdatePrintSize ();
		};

		height_spinner = CreateSpinner (0.1);
		height_spinner.OnValueChanged += (_, _) => {
			if (value_changing) return;
			PixelHeightChosen?.Invoke (GetPixels (height_spinner));
			UpdatePrintSize ();
		};

		width_unit_label = CreateUnitLabel ();
		height_unit_label = CreateUnitLabel ();

		UpdateResolution ();
	}

	/// <summary>
	/// The width in pixels that results from a new print width.
	/// </summary>
	public event Action<int>? PixelWidthChosen;

	/// <summary>
	/// The height in pixels that results from a new print height.
	/// </summary>
	public event Action<int>? PixelHeightChosen;

	public ImageResolution Resolution
		=> resolution with { Value = Math.Round (resolution.Value, 2) };

	/// <summary>
	/// The number of pixels stays the same if the resolution is changed.
	/// </summary>
	public Size PixelSize {
		get => pixel_size;
		set {
			pixel_size = value;
			UpdatePrintSize ();
		}
	}

	/// <summary>
	/// Adds the controls to a grid with three columns.
	/// </summary>
	public void AttachTo (Gtk.Grid grid, int row)
	{
		AttachRow (Translations.GetString ("Resolution:"), resolution_spinner, unit_combobox);
		AttachRow (Translations.GetString ("Print width:"), width_spinner, width_unit_label);
		AttachRow (Translations.GetString ("Print height:"), height_spinner, height_unit_label);

		void AttachRow (string text, Gtk.Widget control, Gtk.Widget unit)
		{
			Gtk.Label label = Gtk.Label.New (text);
			label.Halign = Gtk.Align.End;
			grid.Attach (label, 0, row, 1, 1);
			grid.Attach (control, 1, row, 1, 1);
			grid.Attach (unit, 2, row, 1, 1);
			row++;
		}
	}

	/// <summary>
	/// Lets the print size only be changed if the property of another control is true.
	/// </summary>
	public void BindSensitivity (Gtk.CheckButton source)
	{
		foreach (Gtk.SpinButton spinner in new[] { width_spinner, height_spinner })
			source.BindProperty (
				Gtk.CheckButton.ActivePropertyDefinition.UnmanagedName,
				spinner,
				Gtk.SpinButton.SensitivePropertyDefinition.UnmanagedName,
				GObject.BindingFlags.SyncCreate);
	}

	private static Gtk.SpinButton CreateSpinner (double step)
	{
		Gtk.SpinButton result = Gtk.SpinButton.NewWithRange (ImageResolution.MINIMUM, ImageResolution.MAXIMUM, step);
		result.Digits = 2;
		result.SetActivatesDefaultImmediate (true);
		return result;
	}

	private static Gtk.Label CreateUnitLabel ()
	{
		Gtk.Label result = Gtk.Label.New (null);
		result.Halign = Gtk.Align.Start;
		return result;
	}

	private int GetPixels (Gtk.SpinButton spinner)
		=> Math.Max (1, (int) Math.Round (spinner.Value * resolution.Value));

	private void UpdateResolution ()
	{
		value_changing = true;

		resolution_spinner.Value = resolution.Value;
		unit_combobox.Active = Array.IndexOf (units, resolution.Unit);

		string unit = resolution.Unit == LengthUnit.Inch
			? Translations.GetString ("inches")
			: Translations.GetString ("cm");
		width_unit_label.SetText (unit);
		height_unit_label.SetText (unit);

		value_changing = false;
	}

	private void UpdatePrintSize ()
	{
		value_changing = true;
		width_spinner.Value = pixel_size.Width / resolution.Value;
		height_spinner.Value = pixel_size.Height / resolution.Value;
		value_changing = false;
	}
}
