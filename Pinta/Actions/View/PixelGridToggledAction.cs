using System;
using Pinta.Core;

namespace Pinta.Actions;

internal sealed class PixelGridToggledAction : IActionHandler
{
	private readonly ViewActions view;
	private readonly CanvasGridManager canvas_grid;

	internal PixelGridToggledAction (
		ViewActions view,
		CanvasGridManager canvasGrid)
	{
		this.view = view;
		canvas_grid = canvasGrid;
	}

	void IActionHandler.Initialize ()
	{
		view.PixelGrid.Value = canvas_grid.ShowGrid;
		view.PixelGrid.Toggled += Activated;
		canvas_grid.SettingsChanged += GridSettingsChanged;
	}

	void IActionHandler.Uninitialize ()
	{
		view.PixelGrid.Toggled -= Activated;
		canvas_grid.SettingsChanged -= GridSettingsChanged;
	}

	private void Activated (bool value, bool interactive)
	{
		if (!interactive)
			return;

		canvas_grid.ShowGrid = value;
		canvas_grid.SaveGridSettings ();
	}

	/// <summary>
	/// The grid can also be enabled in the dialog for the size of its cells.
	/// </summary>
	private void GridSettingsChanged (object? sender, EventArgs e)
		=> view.PixelGrid.Value = canvas_grid.ShowGrid;
}
