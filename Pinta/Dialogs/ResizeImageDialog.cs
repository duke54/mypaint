// 
// ResizeImageDialog.cs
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
using Pinta.Core;

namespace Pinta;

public sealed class ResizeImageDialog : Gtk.Dialog
{
	private readonly Gtk.SpinButton percentage_spinner;
	private readonly Gtk.SpinButton width_spinner;
	private readonly Gtk.SpinButton height_spinner;
	private readonly Gtk.CheckButton aspect_checkbox;
	private readonly PrintSizeControls print_size;
	private readonly Gtk.ComboBoxText resampling_combobox;
	private readonly Gtk.CheckButton gamma_checkbox;
	private readonly IWorkspaceService workspace;
	private bool value_changing;

	const int SPACING = 6;

	internal ResizeImageDialog (IChromeService chrome, IWorkspaceService workspace)
	{
		BoxStyle spacedHorizontal = new (
			orientation: Gtk.Orientation.Horizontal,
			spacing: SPACING);

		BoxStyle spacedVertical = new (
			orientation: Gtk.Orientation.Vertical,
			spacing: SPACING);

		Gtk.SpinButton percentageSpinner = Gtk.SpinButton.NewWithRange (1, int.MaxValue, 1);
		percentageSpinner.Value = 100;
		percentageSpinner.OnValueChanged += percentageSpinner_ValueChanged;
		percentageSpinner.SetActivatesDefaultImmediate (true);

		Gtk.SpinButton widthSpinner = Gtk.SpinButton.NewWithRange (1, int.MaxValue, 1);
		widthSpinner.Value = workspace.ImageSize.Width;
		widthSpinner.OnValueChanged += widthSpinner_ValueChanged;
		widthSpinner.SetActivatesDefaultImmediate (true);

		Gtk.SpinButton heightSpinner = Gtk.SpinButton.NewWithRange (1, int.MaxValue, 1);
		heightSpinner.Value = workspace.ImageSize.Height;
		heightSpinner.OnValueChanged += heightSpinner_ValueChanged;
		heightSpinner.SetActivatesDefaultImmediate (true);

		PrintSizeControls printSize = new (workspace.ActiveDocument.Resolution) { PixelSize = workspace.ImageSize };
		printSize.PixelWidthChosen += width => widthSpinner.Value = width;
		printSize.PixelHeightChosen += height => heightSpinner.Value = height;

		Gtk.CheckButton aspectCheckbox = Gtk.CheckButton.NewWithLabel (Translations.GetString ("Maintain aspect ratio"));
		aspectCheckbox.Active = true;

		Gtk.CheckButton percentageRadio = Gtk.CheckButton.NewWithLabel (Translations.GetString ("By percentage:"));
		percentageRadio.Active = true;
		percentageRadio.BindProperty (
			Gtk.CheckButton.ActivePropertyDefinition.UnmanagedName,
			percentageSpinner,
			Gtk.SpinButton.SensitivePropertyDefinition.UnmanagedName,
			GObject.BindingFlags.SyncCreate);

		Gtk.CheckButton absoluteRadio = Gtk.CheckButton.NewWithLabel (Translations.GetString ("By absolute size:"));
		absoluteRadio.SetGroup (percentageRadio);
		absoluteRadio.BindProperty (
			Gtk.CheckButton.ActivePropertyDefinition.UnmanagedName,
			widthSpinner,
			Gtk.SpinButton.SensitivePropertyDefinition.UnmanagedName,
			GObject.BindingFlags.SyncCreate);
		absoluteRadio.BindProperty (
			Gtk.CheckButton.ActivePropertyDefinition.UnmanagedName,
			heightSpinner,
			Gtk.SpinButton.SensitivePropertyDefinition.UnmanagedName,
			GObject.BindingFlags.SyncCreate);
		absoluteRadio.BindProperty (
			Gtk.CheckButton.ActivePropertyDefinition.UnmanagedName,
			aspectCheckbox,
			Gtk.CheckButton.SensitivePropertyDefinition.UnmanagedName,
			GObject.BindingFlags.SyncCreate);

		Gtk.ComboBoxText resamplingCombobox = CreateResamplingCombobox ();

		Gtk.CheckButton gammaCheckbox = Gtk.CheckButton.NewWithLabel (Translations.GetString ("Use gamma correction"));
		gammaCheckbox.Active = true;

		// Pixels are not averaged by this mode.
		void UpdateGammaCheckbox () => gammaCheckbox.Sensitive = GetResamplingMode (resamplingCombobox) != ResamplingMode.NearestNeighbor;
		resamplingCombobox.OnChanged += (_, _) => UpdateGammaCheckbox ();

		printSize.BindSensitivity (absoluteRadio);

		Gtk.Box hboxPercent = GtkExtensions.Box (
			spacedHorizontal,
			[
				percentageRadio,
				percentageSpinner,
				Gtk.Label.New ("%"),
			]);

		Gtk.Label widthLabel = Gtk.Label.New (Translations.GetString ("Width:"));
		widthLabel.Halign = Gtk.Align.End;

		Gtk.Label heightLabel = Gtk.Label.New (Translations.GetString ("Height:"));
		heightLabel.Halign = Gtk.Align.End;

		Gtk.Grid grid = new () {
			RowSpacing = SPACING,
			ColumnSpacing = SPACING,
			ColumnHomogeneous = false,
		};
		grid.Attach (widthLabel, 0, 0, 1, 1);
		grid.Attach (widthSpinner, 1, 0, 1, 1);
		grid.Attach (CreatePixelsLabel (), 2, 0, 1, 1);
		grid.Attach (heightLabel, 0, 1, 1, 1);
		grid.Attach (heightSpinner, 1, 1, 1, 1);
		grid.Attach (CreatePixelsLabel (), 2, 1, 1, 1);
		printSize.AttachTo (grid, 2);
		grid.Attach (aspectCheckbox, 0, 5, 3, 1);
		grid.Attach (Gtk.Label.New (Translations.GetString ("Resampling:")), 0, 6, 1, 1);
		grid.Attach (resamplingCombobox, 1, 6, 2, 1);
		grid.Attach (gammaCheckbox, 1, 7, 2, 1);

		Gtk.Box mainVbox = GtkExtensions.Box (
			spacedVertical,
			[
				hboxPercent,
				absoluteRadio,
				grid,
			]);

		// --- Initialization (Gtk.Window)

		Title = Translations.GetString ("Resize Image");
		TransientFor = chrome.MainWindow;
		Modal = true;

		IconName = Resources.Icons.ImageResize;

		DefaultWidth = 300;
		DefaultHeight = 200;

		// --- Initialization (Gtk.Dialog)

		this.AddCancelOkButtons ();
		this.SetDefaultResponse (Gtk.ResponseType.Ok);

		// --- Initialization

		Gtk.Box contentArea = this.GetContentAreaBox ();
		contentArea.SetAllMargins (12);
		contentArea.Append (mainVbox);

		percentageSpinner.GrabFocus ();

		// --- References to keep

		percentage_spinner = percentageSpinner;
		print_size = printSize;
		width_spinner = widthSpinner;
		height_spinner = heightSpinner;
		aspect_checkbox = aspectCheckbox;
		resampling_combobox = resamplingCombobox;
		gamma_checkbox = gammaCheckbox;

		this.workspace = workspace;
	}

	private static Gtk.ComboBoxText CreateResamplingCombobox ()
	{
		Gtk.ComboBoxText result = new () {
			Hexpand = true,
			Halign = Gtk.Align.Fill,
		};

		foreach (ResamplingMode mode in ResamplingModeExtensions.ResizeModes)
			result.AppendText (mode.GetLabel ());

		result.Active = ResamplingModeExtensions.ResizeModes.IndexOf (ResamplingMode.Bicubic);

		return result;
	}

	private static ResamplingMode GetResamplingMode (Gtk.ComboBoxText combobox)
		=> ResamplingModeExtensions.ResizeModes[combobox.Active];

	public ResizeImageOptions GetResizeImageOptions ()
	{
		Size newSize = new (
			Width: width_spinner.GetValueAsInt (),
			Height: height_spinner.GetValueAsInt ());
		return new (newSize, GetResamplingMode (resampling_combobox), gamma_checkbox.Active, print_size.Resolution);
	}

	private static Gtk.Label CreatePixelsLabel ()
	{
		Gtk.Label result = Gtk.Label.New (Translations.GetString ("pixels"));
		result.Halign = Gtk.Align.Start;
		return result;
	}

	private void heightSpinner_ValueChanged (object? sender, EventArgs e)
	{
		if (value_changing)
			return;

		if (aspect_checkbox.Active)
			SetSize (height_spinner.Value * workspace.ImageSize.Width / workspace.ImageSize.Height, height_spinner.Value);

		UpdatePrintSize ();
	}

	private void widthSpinner_ValueChanged (object? sender, EventArgs e)
	{
		if (value_changing)
			return;

		if (aspect_checkbox.Active)
			SetSize (width_spinner.Value, width_spinner.Value * workspace.ImageSize.Height / workspace.ImageSize.Width);

		UpdatePrintSize ();
	}

	private void percentageSpinner_ValueChanged (object? sender, EventArgs e)
	{
		double proportion = percentage_spinner.GetValueAsInt () / 100.0;
		SetSize (workspace.ImageSize.Width * proportion, workspace.ImageSize.Height * proportion);
		UpdatePrintSize ();
	}

	private void SetSize (double width, double height)
	{
		value_changing = true;
		width_spinner.Value = Math.Max (1, Math.Round (width));
		height_spinner.Value = Math.Max (1, Math.Round (height));
		value_changing = false;
	}

	private void UpdatePrintSize ()
		=> print_size.PixelSize = new Size (width_spinner.GetValueAsInt (), height_spinner.GetValueAsInt ());
}

