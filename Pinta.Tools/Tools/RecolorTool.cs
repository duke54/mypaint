//
// RecolorTool.cs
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

// Some methods from Paint.Net:

/////////////////////////////////////////////////////////////////////////////////
// Paint.NET                                                                   //
// Copyright (C) dotPDN LLC, Rick Brewster, Tom Jackson, and contributors.     //
// Portions Copyright (C) Microsoft Corporation. All Rights Reserved.          //
// See license-pdn.txt for full licensing and attribution details.             //
/////////////////////////////////////////////////////////////////////////////////

using System;
using Cairo;
using Gtk;
using Pinta.Core;

namespace Pinta.Tools;

public class RecolorTool : BaseBrushTool
{
	private readonly IWorkspaceService workspace;


	public RecolorTool (IServiceProvider services) : base (services)
	{
		workspace = services.GetService<IWorkspaceService> ();
	}

	public override string Name => Translations.GetString ("Recolor");
	public override string Icon => Pinta.Resources.Icons.ToolRecolor;
	public override string StatusBarText => Translations.GetString (
		"Left click to replace the secondary color with the primary color." +
		"\nRight click to reverse.");
	public override Gdk.Cursor DefaultCursor => Gdk.Cursor.NewFromTexture (Resources.GetIcon ("Cursor.Recolor.png"), 9, 18, null);
	public override Gdk.Key ShortcutKey => new (Gdk.Constants.KEY_R);
	protected float Tolerance => (float) (ToleranceSlider.GetValue () / 100);
	public override int Priority => 35;
	protected override bool ShowTipOptions => true;

	protected override void OnBuildToolBar (Box tb)
	{
		base.OnBuildToolBar (tb);

		tb.Append (Separator);

		tb.Append (ToleranceLabel);
		tb.Append (ToleranceSlider);
	}

	protected override void OnBeginStroke (Document document)
	{
		BeginStroke (document, blendMode: null);
	}

	protected override void OnMouseMove (Document document, ToolMouseEventArgs e)
	{
		ColorBgra replacement;
		ColorBgra replaced;

		switch (mouse_button) {
			case MouseButton.Left:
				replacement = Palette.PrimaryColor.ToColorBgra ();
				replaced = Palette.SecondaryColor.ToColorBgra ();
				break;
			case MouseButton.Right:
				replacement = Palette.SecondaryColor.ToColorBgra ();
				replaced = Palette.PrimaryColor.ToColorBgra ();
				break;
			default:
				return;
		}

		ImageSurface original = undo_surface!;
		int tolerance = (int) (Tolerance * 256);

		ContinueStroke (document, e, area => {
			ImageSurface recolored = Recolor (original, workspace.ClampToImageSize (area), replaced, replacement, tolerance);
			return g => g.SetSourceSurface (recolored, area.X, area.Y);
		});
	}

	/// <returns>The given area of the image, in which the colors that are similar to one color are replaced.</returns>
	private static ImageSurface Recolor (
		ImageSurface source,
		RectangleI area,
		ColorBgra replaced,
		ColorBgra replacement,
		int tolerance)
	{
		ImageSurface result = CairoExtensions.CreateImageSurface (Format.Argb32, area.Width, area.Height);

		ReadOnlySpan<ColorBgra> sourceData = source.GetReadOnlyPixelData ();
		Span<ColorBgra> resultData = result.GetPixelData ();

		for (int y = 0; y < area.Height; y++) {

			ReadOnlySpan<ColorBgra> sourceRow = sourceData.Slice ((area.Y + y) * source.Width + area.X, area.Width);
			Span<ColorBgra> resultRow = resultData.Slice (y * area.Width, area.Width);

			for (int x = 0; x < area.Width; x++) {
				ColorBgra color = sourceRow[x];
				resultRow[x] =
					ColorBgra.ColorsWithinTolerance (replaced, color, tolerance)
					? AdjustColorDifference (replaced, replacement, color)
					: color;
			}
		}

		result.MarkDirty ();

		return result;
	}

	protected override void OnSaveSettings (ISettingsService settings)
	{
		base.OnSaveSettings (settings);

		if (tolerance_slider is not null)
			settings.PutSetting (SettingNames.RECOLOR_TOLERANCE, (int) tolerance_slider.GetValue ());
	}

	#region Private PDN Methods
	private static ColorBgra AdjustColorDifference (ColorBgra oldColor, ColorBgra newColor, ColorBgra basisColor)
	{
		return ColorBgra.FromBgra (
			b: AdjustColorByte (oldColor.B, newColor.B, basisColor.B),
			g: AdjustColorByte (oldColor.G, newColor.G, basisColor.G),
			r: AdjustColorByte (oldColor.R, newColor.R, basisColor.R),
			a: basisColor.A
		);
	}

	private static byte AdjustColorByte (byte oldByte, byte newByte, byte basisByte)
	{
		if (oldByte > newByte)
			return Utility.ClampToByte (basisByte - (oldByte - newByte));
		else
			return Utility.ClampToByte (basisByte + (newByte - oldByte));
	}
	#endregion

	private Label? tolerance_label;
	private Scale? tolerance_slider;
	private Separator? separator;

	private Label ToleranceLabel => tolerance_label ??= Label.New (string.Format ("  {0}: ", Translations.GetString ("Tolerance")));
	private Scale ToleranceSlider => tolerance_slider ??= GtkExtensions.CreateToolBarSlider (0, 100, 1, Settings.GetSetting (SettingNames.RECOLOR_TOLERANCE, 50));
	private Separator Separator => separator ??= GtkExtensions.CreateToolBarSeparator ();
}
