// 
// SimpleHistoryItem.cs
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
using Cairo;

namespace Pinta.Core;

public sealed class SimpleHistoryItem : BaseHistoryItem
{
	private readonly SurfaceDiff? surface_diff;

	/// <summary>
	/// The pixels of <see cref="old_surface"/> after it was moved to a file
	/// </summary>
	private StoredSurface? stored_surface;

	ImageSurface? old_surface;
	int layer_index;

	public SimpleHistoryItem (string icon, string text, ImageSurface oldSurface, int layerIndex) : base (icon, text)
	{
		var doc = PintaCore.Workspace.ActiveDocument;

		layer_index = layerIndex;

		surface_diff = SurfaceDiff.Create (oldSurface, doc.Layers[layer_index].Surface);

		// If the diff was too big, store the original surface, else, dispose it
		if (surface_diff == null)
			old_surface = oldSurface;
	}

	public SimpleHistoryItem (string icon, string text) : base (icon, text)
	{
	}

	public override void Undo ()
	{
		Swap ();
	}

	public override void Redo ()
	{
		Swap ();
	}

	private void Swap ()
	{
		var doc = PintaCore.Workspace.ActiveDocument;

		// Grab the original surface
		ImageSurface surf = doc.Layers[layer_index].Surface;

		if (surface_diff != null) {
			surface_diff.ApplyAndSwap (surf);
			PintaCore.Workspace.Invalidate (surface_diff.GetBounds ());
		} else {
			if (stored_surface is not null) {
				old_surface = stored_surface.Load ();
				stored_surface = null;
			}

			// Undo to the "old" surface
			doc.Layers[layer_index].Surface = old_surface!; // NRT - Will be not-null if surface_diff is null

			// Store the original surface for Redo
			old_surface = surf;

			PintaCore.Workspace.Invalidate ();
		}
	}

	public override void ReduceMemory ()
	{
		surface_diff?.ReduceMemory ();

		if (old_surface is null || old_surface.Width * old_surface.Height < StoredPixels.MinimumFileLength)
			return;

		stored_surface = new StoredSurface (old_surface);
		old_surface = null;
	}

	/// <summary>
	/// A complete surface whose pixels are in a file, if possible.
	/// </summary>
	private sealed class StoredSurface
	{
		private readonly Format format;
		private readonly Size size;
		private readonly StoredPixels pixels;

		public StoredSurface (ImageSurface surface)
		{
			format = surface.Format;
			size = surface.GetSize ();
			pixels = new StoredPixels (surface.GetReadOnlyPixelData ().ToArray ());
			pixels.MoveToFileAsync ();
			surface.Dispose ();
		}

		public ImageSurface Load ()
		{
			ImageSurface result = CairoExtensions.CreateImageSurface (format, size.Width, size.Height);
			pixels.Load ().AsSpan ().CopyTo (result.GetPixelData ());
			result.MarkDirty ();
			return result;
		}
	}

	public void TakeSnapshotOfLayer (int layerIndex)
	{
		var doc = PintaCore.Workspace.ActiveDocument;

		layer_index = layerIndex;
		old_surface = doc.Layers[layerIndex].Surface.Clone ();
	}

	public void TakeSnapshotOfLayer (UserLayer layer)
	{
		var doc = PintaCore.Workspace.ActiveDocument;

		layer_index = doc.Layers.IndexOf (layer);
		old_surface = layer.Surface.Clone ();
	}
}
