/////////////////////////////////////////////////////////////////////////////////
// Paint.NET                                                                   //
// Copyright (C) dotPDN LLC, Rick Brewster, Tom Jackson, and contributors.     //
// Portions Copyright (C) Microsoft Corporation. All Rights Reserved.          //
// See license-pdn.txt for full licensing and attribution details.             //
//                                                                             //
// Ported to Pinta by: Hanh Pham <hanh.pham@gmx.com>                           //
/////////////////////////////////////////////////////////////////////////////////

using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

public sealed class MedianEffect : BaseEffect
{
	public override string Icon => Resources.Icons.EffectsNoiseMedian;

	public sealed override bool IsTileable => true;

	public override string Name => Translations.GetString ("Median");

	public override bool IsConfigurable => true;

	public override string EffectMenuCategory => Translations.GetString ("Noise");

	public MedianData Data => (MedianData) EffectData!;  // NRT - Set in constructor

	private readonly IChromeService chrome;
	private readonly IWorkspaceService workspace;
	public MedianEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		workspace = services.GetService<IWorkspaceService> ();
		EffectData = new MedianData ();
	}

	public override Task<bool> LaunchConfiguration ()
		=> chrome.LaunchSimpleEffectDialog (this, workspace);

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI roi)
		=> CircularWindow.Render (
			new PercentileWindow (Data.Percentile),
			Data.Radius,
			GetRenderData (() => CircularWindow.GetStraightColors (source)),
			source,
			destination,
			roi);

	public sealed class MedianData : EffectData
	{
		[Caption ("Radius")]
		[MinimumValue (1), MaximumValue (200)]
		public int Radius { get; set; } = 10;

		[Caption ("Percentile")]
		[MinimumValue (0), MaximumValue (100)]
		public int Percentile { get; set; } = 50;

		[Skip]
		public override bool IsDefault => Radius == 0;
	}
}
