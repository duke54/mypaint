//
// UserLayer.cs
//
// Author:
//       Andrew Davis <andrew.3.1415@gmail.com>
//
// Copyright (c) 2013 Andrew Davis, GSoC 2012 and GSoC 2013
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

using System.Collections.Generic;
using System.Collections.ObjectModel;
using Cairo;

namespace Pinta.Core;

/// <summary>
/// A UserLayer is a Layer that the user interacts with directly. Each UserLayer contains special layers
/// and some other special variables that allow for re-editability of various things.
/// </summary>
public sealed class UserLayer : Layer
{
	//Special layers to be drawn on to keep things editable by drawing them separately from the UserLayers.
	internal Collection<ReEditableLayer> ReEditableLayers { get; } = [];

	//Call the base class constructor and setup the engines.
	public UserLayer (ImageSurface surface)
		: this (surface, false, 1f, "")
	{ }

	//Call the base class constructor and setup the engines.
	public UserLayer (
		ImageSurface surface,
		bool hidden,
		double opacity,
		string name
	)
		: base (surface, hidden, opacity, name)
	{
	}

	#region Content

	/// <summary>
	/// More versions of the content are only needed if many changes that move or cut the pixels are undone.
	/// </summary>
	private const int MAXIMUM_CONTENTS = 20;

	/// <summary>
	/// The texts and shapes that this layer has shown, with the newest one at the end. Each of them only belongs to the
	/// pixels with the same fingerprint. For this reason, other changes of the layer don't have to be observed, and a text
	/// can be edited again as soon as such a change is undone.
	/// </summary>
	private readonly List<LayerContent> contents = [];

	/// <summary>
	/// Remembers which text or shape is shown by the current pixels.
	/// </summary>
	/// <param name="kind">See <see cref="LayerContent"/>.</param>
	/// <param name="data">See <see cref="LayerContent"/>.</param>
	public void SetContent (string kind, string data)
	{
		// The text could be outside of the image.
		if (PixelFingerprint.Calculate (Surface) is (RectangleI area, string fingerprint))
			AddContent (new LayerContent (kind, data, area.X, area.Y, fingerprint));
	}

	/// <summary>
	/// Adds the content from an image file.
	/// </summary>
	public void AddContent (LayerContent content)
	{
		contents.RemoveAll (other => other.Fingerprint == content.Fingerprint);

		if (contents.Count == MAXIMUM_CONTENTS)
			contents.RemoveAt (0);

		contents.Add (content);
	}

	/// <summary>
	/// Finds the text or the shape that is shown by the current pixels.
	/// </summary>
	/// <returns>The content, or null if there is none, or if the pixels have been changed in a different way.</returns>
	public LayerContentMatch? FindContent ()
	{
		if (contents.Count == 0 || PixelFingerprint.Calculate (Surface) is not (RectangleI area, string fingerprint))
			return null;

		return contents.Find (content => content.Fingerprint == fingerprint) is LayerContent result ? new (result, area) : null;
	}

	internal void CopyContents (UserLayer source)
	{
		foreach (LayerContent content in source.contents)
			AddContent (content);
	}

	/// <summary>
	/// Keeps the content after the pixels have been moved, also if some of them have been cut off.
	/// </summary>
	/// <param name="previous">The content before the change</param>
	/// <param name="distance">How far the pixels have been moved</param>
	private void KeepContent (LayerContentMatch? previous, PointI distance)
	{
		if (previous is not LayerContentMatch match || PixelFingerprint.Calculate (Surface) is not (RectangleI area, string fingerprint))
			return;

		AddContent (match.Content with {
			X = area.X - match.Offset.X - distance.X,
			Y = area.Y - match.Offset.Y - distance.Y,
			Fingerprint = fingerprint,
		});
	}

	#endregion

	public override void ApplyTransform (
		Matrix xform,
		Size old_size,
		Size new_size)
	{
		base.ApplyTransform (xform, old_size, new_size);

		foreach (ReEditableLayer rel in ReEditableLayers) {
			if (rel.IsLayerSetup)
				rel.Layer.ApplyTransform (xform, old_size, new_size);
		}
	}

	public void Rotate (
		DegreesAngle angle,
		Size old_size,
		Size new_size)
	{
		RadiansAngle radians = angle.ToRadians ();

		Matrix xform = CairoExtensions.CreateIdentityMatrix ();
		xform.Translate (new_size.Width / 2.0, new_size.Height / 2.0);
		xform.Rotate (radians.Radians);
		xform.Translate (-old_size.Width / 2.0, -old_size.Height / 2.0);

		ApplyTransform (xform, old_size, new_size);
	}

	public override void Crop (RectangleI rect, DocumentSelection? selection)
	{
		// If the selection has a different form, the removed parts would appear again as soon as a text is edited.
		LayerContentMatch? content = selection is null || selection.IsRectangle (rect) ? FindContent () : null;

		base.Crop (rect, selection);

		KeepContent (content, new PointI (-rect.X, -rect.Y));

		foreach (ReEditableLayer rel in ReEditableLayers)
			if (rel.IsLayerSetup)
				rel.Layer.Crop (rect, selection);
	}

	public override void ResizeCanvas (Size newSize, Anchor anchor)
	{
		LayerContentMatch? content = FindContent ();
		PointI delta = new (Surface.Width - newSize.Width, Surface.Height - newSize.Height);

		base.ResizeCanvas (newSize, anchor);

		KeepContent (content, GetAnchorPoint (delta, anchor));

		foreach (ReEditableLayer rel in ReEditableLayers)
			if (rel.IsLayerSetup)
				rel.Layer.ResizeCanvas (newSize, anchor);
	}

	public override void Resize (Size newSize, ResamplingMode resamplingMode, bool gammaCorrection)
	{
		base.Resize (newSize, resamplingMode, gammaCorrection);

		foreach (ReEditableLayer rel in ReEditableLayers)
			if (rel.IsLayerSetup)
				rel.Layer.Resize (newSize, resamplingMode, gammaCorrection);
	}

	/// <summary>
	/// Returns a list of the layers to paint for this top-level layer.
	/// This includes the primary layer and any active re-editable layers.
	/// </summary>
	public IEnumerable<Layer> GetLayersToPaint ()
	{
		yield return this;

		foreach (ReEditableLayer rel in ReEditableLayers) {
			if (rel.IsLayerSetup)
				yield return rel.Layer;
		}
	}
}
