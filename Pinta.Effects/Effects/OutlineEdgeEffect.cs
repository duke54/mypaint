/////////////////////////////////////////////////////////////////////////////////
// Paint.NET                                                                   //
// Copyright (C) dotPDN LLC, Rick Brewster, Tom Jackson, and contributors.     //
// Portions Copyright (C) Microsoft Corporation. All Rights Reserved.          //
// See license-pdn.txt for full licensing and attribution details.             //
//                                                                             //
// Ported to Pinta by: Hanh Pham <hanh.pham@gmx.com>                           //
/////////////////////////////////////////////////////////////////////////////////

using System;
using System.Runtime.Intrinsics;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

public sealed class OutlineEdgeEffect : BaseEffect
{
	public override string Icon => Resources.Icons.EffectsStylizeOutline;

	public sealed override bool IsTileable => true;

	public override string Name => Translations.GetString ("Outline Edge");

	public override bool IsConfigurable => true;

	public override string EffectMenuCategory => Translations.GetString ("Stylize");

	public OutlineEdgeData Data => (OutlineEdgeData) EffectData!;  // NRT - Set in constructor

	private readonly IChromeService chrome;
	private readonly IWorkspaceService workspace;
	public OutlineEdgeEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		workspace = services.GetService<IWorkspaceService> ();
		EffectData = new OutlineEdgeData ();
	}

	public override Task<bool> LaunchConfiguration ()
		=> chrome.LaunchSimpleEffectDialog (this, workspace);

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI roi)
		=> CircularWindow.Render (
			new Window (Data.Intensity),
			Data.Thickness,
			GetRenderData (() => CircularWindow.GetStraightColors (source)),
			source,
			destination,
			roi);

	/// <summary>
	/// Determines the difference between a high and a low percentile, which is large near an edge.
	/// </summary>
	private struct Window (int intensity) : CircularWindow.IContent
	{
		private ColorHistogram histogram = new ();
		private ColorHistogram.Marker low;
		private ColorHistogram.Marker high;

		public void Clear ()
		{
			histogram.Clear ();
			low.Clear ();
			high.Clear ();
		}

		public void Add (ColorBgra color)
		{
			Vector128<int> widened = ColorHistogram.Widen (color);
			histogram.Add (color, 1);
			low.Add (widened);
			high.Add (widened);
		}

		public void Remove (ColorBgra color)
		{
			Vector128<int> widened = ColorHistogram.Widen (color);
			histogram.Add (color, -1);
			low.Remove (widened);
			high.Remove (widened);
		}

		public ColorBgra GetResult (ColorBgra center, ColorBgra original)
		{
			ColorBgra lowColor = low.Find (histogram, histogram.Area * (100 - intensity) / 200);
			ColorBgra highColor = high.Find (histogram, histogram.Area * (100 + intensity) / 200);

			return ColorBgra.FromBgra (
				b: (byte) (255 - (highColor.B - lowColor.B)),
				g: (byte) (255 - (highColor.G - lowColor.G)),
				r: (byte) (255 - (highColor.R - lowColor.R)),
				a: highColor.A)
				.ToPremultipliedAlpha ();
		}
	}

	public sealed class OutlineEdgeData : EffectData
	{
		[Caption ("Thickness")]
		[MinimumValue (1), MaximumValue (200)]
		public int Thickness { get; set; } = 3;

		[Caption ("Intensity")]
		[MinimumValue (0), MaximumValue (100)]
		public int Intensity { get; set; } = 50;

		[Skip]
		public override bool IsDefault => Thickness == 0;
	}
}
