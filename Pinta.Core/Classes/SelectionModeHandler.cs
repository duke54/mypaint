// 
// SelectionModeHandler.cs
//  
// Author:
//       Andrew Davis <andrew.3.1415@gmail.com>
// 
// Copyright (c) 2013 Andrew Davis, GSoC 2013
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
using System.Collections.Generic;
using ClipperLib;

namespace Pinta.Core;

public sealed class SelectionModeHandler
{
	private Gtk.Label? selection_label;
	private ToolBarComboBox? selection_combo_box;

	private CombineMode selected_mode;
	private readonly IReadOnlyDictionary<string, CombineMode> combine_modes;

	public SelectionModeHandler (SystemManager system)
	{
		combine_modes = new Dictionary<string, CombineMode> () {
			[Translations.GetString ("Replace")] = CombineMode.Replace,
			// Translators: {0} is 'Ctrl', or a platform-specific key such as 'Command' on macOS.
			[Translations.GetString ("Union (+) ({0} + Left Click)", system.CtrlLabel ())] = CombineMode.Union,
			// Translators: {0} is 'Alt', or a platform-specific key such as 'Option' on macOS.
			[Translations.GetString ("Exclude (-) ({0} + Left Click)", GtkExtensions.AltLabel ())] = CombineMode.Exclude,
			// Translators: {0} is 'Ctrl', or a platform-specific key such as 'Command' on macOS.
			[Translations.GetString ("Xor ({0} + Right Click)", system.CtrlLabel ())] = CombineMode.Xor,
			// Translators: {0} is 'Alt', or a platform-specific key such as 'Option' on macOS.
			[Translations.GetString ("Intersect ({0} + Right Click)", GtkExtensions.AltLabel ())] = CombineMode.Intersect,
		};
	}

	public void BuildToolbar (Gtk.Box tb, ISettingsService settings)
	{
		selection_label ??= Gtk.Label.New (Translations.GetString (" Selection Mode: "));

		tb.Append (selection_label);

		if (selection_combo_box == null) {
			selection_combo_box = new ToolBarComboBox (170, 0, false);

			selection_combo_box.ComboBox.OnChanged += (o, e) => {
				selected_mode = combine_modes[selection_combo_box.ComboBox.GetActiveText ()!];
			};

			foreach (var mode in combine_modes)
				selection_combo_box.ComboBox.AppendText (mode.Key);

			selection_combo_box.ComboBox.Active = settings.GetSetting (SettingNames.SELECTION_COMBINE_MODE, 0);
		}

		tb.Append (selection_combo_box);
	}

	private ToolBarDropDownButton? quality_button;

	/// <summary>
	/// The user has chosen a different quality for the edges of the selection.
	/// </summary>
	public event EventHandler? QualityChanged;

	/// <summary>
	/// Loads the settings that affect all tools.
	/// </summary>
	public void LoadSettings (ISettingsService settings)
	{
		DocumentSelection.UseAntialiasing = settings.GetSetting (SettingNames.SELECTION_QUALITY, 0) == 0;
		FlipScope = settings.GetSetting (SettingNames.SELECTION_FLIP_SCOPE, 0) == 0 ? SelectionFlipScope.Global : SelectionFlipScope.Local;
	}

	/// <summary>
	/// Adds the button for the quality of the selection.
	/// </summary>
	public void BuildQualityToolbar (Gtk.Box tb)
	{
		if (quality_button is null) {

			quality_button = new ToolBarDropDownButton ();
			quality_button.AddItem (Translations.GetString ("Antialiased Selection Quality"), Resources.Icons.SelectionAntialiased);
			quality_button.AddItem (Translations.GetString ("Pixelated Selection Quality"), Resources.Icons.SelectionPixelated);
			quality_button.SelectedIndex = DocumentSelection.UseAntialiasing ? 0 : 1;

			quality_button.SelectedItemChanged += (_, _) => {
				DocumentSelection.UseAntialiasing = quality_button.SelectedIndex == 0;
				QualityChanged?.Invoke (this, EventArgs.Empty);
			};
		}

		tb.Append (quality_button);
	}

	private SelectionFlipScope flip_scope = SelectionFlipScope.Global;

	/// <summary>
	/// How a selection that consists of several areas is flipped.
	/// </summary>
	public SelectionFlipScope FlipScope {
		get => flip_scope;
		set {
			if (flip_scope == value)
				return;

			flip_scope = value;
			FlipScopeChanged?.Invoke (this, EventArgs.Empty);
		}
	}

	public event EventHandler? FlipScopeChanged;

	private Gtk.Widget[]? flip_widgets;

	/// <summary>
	/// Adds the commands that flip the selected areas.
	/// </summary>
	public void BuildFlipToolbar (Gtk.Box tb)
	{
		flip_widgets ??= [
			GtkExtensions.CreateToolBarSeparator (),
			CreateFlipButton (PintaCore.Actions.Edit.FlipSelectionHorizontal),
			CreateFlipButton (PintaCore.Actions.Edit.FlipSelectionVertical),
			CreateFlipScopeButton ()];

		foreach (Gtk.Widget widget in flip_widgets)
			tb.Append (widget);
	}

	private static Gtk.Button CreateFlipButton (Command command)
	{
		Gtk.Button button = command.CreateToolBarItem (force_icon_only: true);

		// The keyboard still belongs to the tool after a click.
		button.FocusOnClick = false;
		return button;
	}

	private ToolBarDropDownButton CreateFlipScopeButton ()
	{
		ToolBarDropDownButton button = new ();
		button.AddItem (EditActions.GetLabel (SelectionFlipScope.Global), Resources.Icons.SelectionFlipGlobal);
		button.AddItem (EditActions.GetLabel (SelectionFlipScope.Local), Resources.Icons.SelectionFlipLocal);
		button.SelectedIndex = (int) FlipScope;

		button.SelectedItemChanged += (_, _) => FlipScope = (SelectionFlipScope) button.SelectedIndex;
		FlipScopeChanged += (_, _) => button.SelectedIndex = (int) FlipScope;
		return button;
	}

	/// <summary>
	/// Determine the current combine mode - various combinations of left/right click
	/// and Ctrl/Shift can override the selected mode from the toolbar.
	/// </summary>
	public CombineMode DetermineCombineMode (ToolMouseEventArgs args)
		=> GetCombineMode (args.MouseButton, args.IsControlPressed, args.IsAltPressed) ?? selected_mode;

	/// <returns>The mode that belongs to a mouse button and the pressed keys, or null for the mode of the toolbar.</returns>
	internal static CombineMode? GetCombineMode (MouseButton button, bool isControlPressed, bool isAltPressed)
		=> (button, isControlPressed, isAltPressed) switch {
			(MouseButton.Left, true, _) => CombineMode.Union,
			(MouseButton.Left, _, true) => CombineMode.Exclude,
			(MouseButton.Right, true, _) => CombineMode.Xor,
			(MouseButton.Right, _, true) => CombineMode.Intersect,
			(MouseButton.Right, _, _) => CombineMode.Exclude,
			_ => null,
		};

	public static void PerformSelectionMode (Document doc, CombineMode mode, List<List<IntPoint>> polygons)
	{
		doc.Selection = doc.PreviousSelection.Clone ();
		doc.Selection.Visible = true;

		//Make sure time isn't wasted if the CombineMode is Replace - Replace is much simpler than the other 4 selection modes.
		switch (mode) {
			case CombineMode.Replace:
				PerformSelectionReplace (doc, polygons);
				break;
			default:
				PerformSelectionWithMode (doc, mode, polygons);
				break;
		}

		doc.Selection.MarkDirty ();
	}

	private static void PerformSelectionWithMode (Document doc, CombineMode mode, List<List<IntPoint>> polygons)
	{
		List<List<IntPoint>> resultingPolygons = new ();

		//Specify the Clipper Subject (the previous Polygons) and the Clipper Clip (the new Polygons).
		//Note: for Union, ignore the Clipper Library instructions - the new polygon(s) should be Clips, not Subjects!
		doc.Selection.SelectionClipper.AddPaths (doc.Selection.SelectionPolygons, PolyType.ptSubject, true);
		doc.Selection.SelectionClipper.AddPaths (polygons, PolyType.ptClip, true);

		switch (mode) {
			case CombineMode.Xor:
				//Xor means "Combine both Polygon sets, but leave out any areas of intersection between the two."
				doc.Selection.SelectionClipper.Execute (ClipType.ctXor, resultingPolygons);
				break;
			case CombineMode.Exclude:
				//Exclude == Difference

				//Exclude/Difference means "Subtract any overlapping areas of the new Polygon set from the old Polygon set."
				doc.Selection.SelectionClipper.Execute (ClipType.ctDifference, resultingPolygons);
				break;
			case CombineMode.Intersect:
				//Intersect means "Leave only the overlapping areas between the new and old Polygon sets."
				doc.Selection.SelectionClipper.Execute (ClipType.ctIntersection, resultingPolygons);
				break;
			default:
				//Default should only be *CombineMode.Union*, but just in case...

				//Union means "Combine both Polygon sets, and keep any overlapping areas as well."
				doc.Selection.SelectionClipper.Execute (ClipType.ctUnion, resultingPolygons);
				break;
		}

		//After using Clipper, it has to be cleared so there are no conflicts with its next usage.
		doc.Selection.SelectionClipper.Clear ();

		//Set the resulting selection path to the calculated ("clipped") selection path.
		doc.Selection.SelectionPolygons = resultingPolygons;
	}

	private static void PerformSelectionReplace (Document doc, List<List<IntPoint>> polygons)
	{
		//Clear any previously stored Polygons.
		doc.Selection.SelectionPolygons.Clear ();

		//Set the resulting selection path to the new selection path.
		doc.Selection.SelectionPolygons = polygons;
	}

	public void OnSaveSettings (ISettingsService settings)
	{
		if (selection_combo_box is not null)
			settings.PutSetting (SettingNames.SELECTION_COMBINE_MODE, selection_combo_box.ComboBox.Active);

		settings.PutSetting (SettingNames.SELECTION_QUALITY, DocumentSelection.UseAntialiasing ? 0 : 1);
		settings.PutSetting (SettingNames.SELECTION_FLIP_SCOPE, (int) FlipScope);
	}
}

public enum CombineMode
{
	Union,
	Xor,
	Exclude,
	Replace,
	Intersect,
}
