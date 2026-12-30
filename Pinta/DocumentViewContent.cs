// 
// DocumentViewContent.cs
//  
// Author:
//       Jonathan Pobst <monkey@jpobst.com>
// 
// Copyright (c) 2015 Jonathan Pobst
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
using System.Linq;
using Pinta.Core;
using Pinta.Docking;
using Pinta.Gui.Widgets;

namespace Pinta;

internal sealed class DocumentViewContent : IDockNotebookItem
{
	private readonly CanvasWindow canvas_window;

	private readonly CanvasRenderer thumbnail_renderer = new (
		PintaCore.LivePreview,
		PintaCore.Workspace,
		enableLivePreview: false);

	public Document Document { get; }

	public DocumentViewContent (Document document, CanvasWindow canvasWindow)
	{
		Document = document;
		canvas_window = canvasWindow;

		document.History.HistoryItemAdded += HandleContentChanged;
		document.History.ActionUndone += HandleContentChanged;
		document.History.ActionRedone += HandleContentChanged;
		document.Layers.LayerPropertyChanged += HandleContentChanged;
		document.IsDirtyChanged += (o, e) => LabelChanged?.Invoke (this, EventArgs.Empty);
		document.Renamed += (o, e) => { LabelChanged?.Invoke (this, EventArgs.Empty); };
	}

	private void HandleContentChanged (object? sender, EventArgs e)
		=> ThumbnailChanged?.Invoke (this, EventArgs.Empty);

	public event EventHandler? LabelChanged;
	public event EventHandler? ThumbnailChanged;

	public string Label => Document.DisplayName + (Document.IsDirty ? "*" : string.Empty);

	public bool IsModified => Document.IsDirty;

	public Gtk.Widget Widget => canvas_window;

	public Cairo.ImageSurface CreateThumbnail (Size maximumSize)
	{
		Size imageSize = Document.ImageSize;

		// Small images are shown with their original size.
		double scale = Math.Min (
			1,
			Math.Min (maximumSize.Width / (double) imageSize.Width, maximumSize.Height / (double) imageSize.Height));

		Size size = new (
			Math.Max (1, (int) (imageSize.Width * scale)),
			Math.Max (1, (int) (imageSize.Height * scale)));

		Cairo.ImageSurface result = CairoExtensions.CreateImageSurface (Cairo.Format.Argb32, size.Width, size.Height);

		thumbnail_renderer.Initialize (imageSize, size);
		thumbnail_renderer.Render (Document.Layers.GetLayersToPaint (includeToolLayer: false).ToList (), result, PointI.Zero);

		return result;
	}
}
