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

// Some functions are from Paint.NET:

/////////////////////////////////////////////////////////////////////////////////
// Paint.NET                                                                   //
// Copyright (C) dotPDN LLC, Rick Brewster, Tom Jackson, and contributors.     //
// Portions Copyright (C) Microsoft Corporation. All Rights Reserved.          //
// See license-pdn.txt for full licensing and attribution details.             //
/////////////////////////////////////////////////////////////////////////////////

using System;
using System.Threading.Tasks;
using Cairo;

namespace Pinta.Core;

partial class CairoExtensions
{
	public static void BlendSurface (
		this Context g,
		Surface src,
		BlendMode mode = BlendMode.Normal,
		double opacity = 1.0)
	{
		g.Save ();

		g.SetSourceSurface (src, 0, 0);
		g.PaintWithBlendMode (mode, opacity);

		g.Restore ();
	}

	public static void BlendSurface (
		this Context g,
		Surface src,
		RectangleD roi,
		BlendMode mode = BlendMode.Normal,
		double opacity = 1.0)
	{
		g.Save ();

		g.Rectangle (roi);
		g.Clip ();
		g.SetSourceSurface (src, 0, 0);
		g.PaintWithBlendMode (mode, opacity);

		g.Restore ();
	}
	public static void BlendSurface (
		this Context g,
		Surface src,
		PointD offset,
		BlendMode mode = BlendMode.Normal,
		double opacity = 1.0)
	{
		g.Save ();

		g.Translate (offset.X, offset.Y);
		g.SetSourceSurface (src, 0, 0);
		g.PaintWithBlendMode (mode, opacity);

		g.Restore ();
	}

	/// <summary>
	/// Paints the current source with a blend mode.
	/// The transformation of the context must not have changed since its source was set.
	/// </summary>
	public static void PaintWithBlendMode (
		this Context g,
		BlendMode mode,
		double opacity = 1.0)
	{
		if (CreateBlendOp (mode) is UserBlendOp blendOp) {
			PaintWithBlendOp (g, blendOp, opacity);
			return;
		}

		g.Save ();
		g.Operator = GetBlendModeOperator (mode);
		g.PaintWithAlpha (opacity);
		g.Restore ();
	}

	/// <summary>
	/// Returns the pixel operation for the blend modes that Cairo does not offer as an operator.
	/// </summary>
	private static UserBlendOp? CreateBlendOp (BlendMode mode)
		=> mode switch {
			BlendMode.Additive => new UserBlendOps.AdditiveBlendOp (),
			BlendMode.Glow => new UserBlendOps.GlowBlendOp (),
			BlendMode.Negation => new UserBlendOps.NegationBlendOp (),
			BlendMode.Reflect => new UserBlendOps.ReflectBlendOp (),
			BlendMode.Xor => new UserBlendOps.XorBlendOp (),
			_ => null,
		};

	private static void PaintWithBlendOp (Context g, UserBlendOp blendOp, double opacity)
	{
		g.Save ();

		Matrix transform = CreateIdentityMatrix ();
		g.GetMatrix (transform);

		// The rest of this method works with the pixels of the target.
		using Pattern source = g.GetSource ();
		g.IdentityMatrix ();
		g.ClipExtents (out double left, out double top, out double right, out double bottom);

		int x = (int) Math.Floor (left);
		int y = (int) Math.Floor (top);
		int width = (int) Math.Ceiling (right) - x;
		int height = (int) Math.Ceiling (bottom) - y;

		if (width <= 0 || height <= 0) {
			g.Restore ();
			return;
		}

		using ImageSurface topPixels = CreateImageSurface (Format.Argb32, width, height);
		using (Context topContext = new (topPixels)) {
			topContext.Translate (-x, -y);
			topContext.Transform (transform);
			topContext.SetSource (source);
			topContext.PaintWithAlpha (opacity);
		}

		using ImageSurface result = CreateImageSurface (Format.Argb32, width, height);
		using (Context resultContext = new (result)) {
			using Surface target = g.GetTarget ();
			resultContext.SetSourceSurface (target, -x, -y);
			resultContext.Operator = Operator.Source;
			resultContext.Paint ();
		}

		topPixels.Flush ();
		result.Flush ();

		Parallel.For (0, height, row => {
			ReadOnlySpan<ColorBgra> topRow = topPixels.GetReadOnlyPixelData ().Slice (row * width, width);
			Span<ColorBgra> resultRow = result.GetPixelData ().Slice (row * width, width);
			for (int i = 0; i < width; i++) {
				if (topRow[i].A != 0)
					resultRow[i] = blendOp.Apply (resultRow[i], topRow[i]);
			}
		});

		result.MarkDirty ();

		g.SetSourceSurface (result, x, y);
		g.Operator = Operator.Source;
		g.Paint ();
		g.Restore ();
	}

	private static Operator GetBlendModeOperator (BlendMode mode)
		=> mode switch {
			BlendMode.Normal => Operator.Over,
			BlendMode.Multiply => (Operator) ExtendedOperators.Multiply,
			BlendMode.ColorBurn => (Operator) ExtendedOperators.ColorBurn,
			BlendMode.ColorDodge => (Operator) ExtendedOperators.ColorDodge,
			BlendMode.HardLight => (Operator) ExtendedOperators.HardLight,
			BlendMode.SoftLight => (Operator) ExtendedOperators.SoftLight,
			BlendMode.Overlay => (Operator) ExtendedOperators.Overlay,
			BlendMode.Difference => (Operator) ExtendedOperators.Difference,
			BlendMode.Color => (Operator) ExtendedOperators.HslColor,
			BlendMode.Luminosity => (Operator) ExtendedOperators.HslLuminosity,
			BlendMode.Hue => (Operator) ExtendedOperators.HslHue,
			BlendMode.Saturation => (Operator) ExtendedOperators.HslSaturation,
			BlendMode.Lighten => (Operator) ExtendedOperators.Lighten,
			BlendMode.Darken => (Operator) ExtendedOperators.Darken,
			BlendMode.Screen => (Operator) ExtendedOperators.Screen,
			_ => throw new ArgumentOutOfRangeException (nameof (mode)),
		};

	private static Status Xor (this Region region, Region other)
		=> RegionXor (region.Handle, other.Handle);

	public enum ExtendedOperators
	{
		Clear = 0,

		Source = 1,
		SourceOver = 2,
		SourceIn = 3,
		SourceOut = 4,
		SourceAtop = 5,

		Destination = 6,
		DestinationOver = 7,
		DestinationIn = 8,
		DestinationOut = 9,
		DestinationAtop = 10,

		Xor = 11,
		Add = 12,
		Saturate = 13,

		Multiply = 14,
		Screen = 15,
		Overlay = 16,
		Darken = 17,
		Lighten = 18,
		ColorDodge = 19,
		ColorBurn = 20,
		HardLight = 21,
		SoftLight = 22,
		Difference = 23,
		Exclusion = 24,
		HslHue = 25,
		HslSaturation = 26,
		HslColor = 27,
		HslLuminosity = 28,
	}
}
