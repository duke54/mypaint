/////////////////////////////////////////////////////////////////////////////////
// Paint.NET                                                                   //
// Copyright (C) dotPDN LLC, Rick Brewster, Tom Jackson, and contributors.     //
// Portions Copyright (C) Microsoft Corporation. All Rights Reserved.          //
// See license-pdn.txt for full licensing and attribution details.             //
//                                                                             //
// Ported to Pinta by: Krzysztof Marecki <marecki.krzysztof@gmail.com>         //
/////////////////////////////////////////////////////////////////////////////////

using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

public sealed class SharpenEffect : BaseEffect
{
	public override string Icon => Pinta.Resources.Icons.EffectsPhotoSharpen;

	public sealed override bool IsTileable => true;

	public override string Name => Translations.GetString ("Sharpen");

	public override bool IsConfigurable => true;

	public override string EffectMenuCategory => Translations.GetString ("Photo");

	public SharpenData Data => (SharpenData) EffectData!;  // NRT - Set in constructor

	private readonly IChromeService chrome;
	private readonly IWorkspaceService workspace;
	public SharpenEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		workspace = services.GetService<IWorkspaceService> ();
		EffectData = new SharpenData ();
	}

	public override Task<bool> LaunchConfiguration ()
		=> chrome.LaunchSimpleEffectDialog (this, workspace);

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI roi)
		=> CircularWindow.Render (
			new Window (),
			Data.Amount,
			GetRenderData (() => CircularWindow.GetStraightColors (source)),
			source,
			destination,
			roi);

	private struct Window () : CircularWindow.IContent
	{
		private PercentileWindow median = new (50);

		public void Clear () => median.Clear ();
		public void Add (ColorBgra color) => median.Add (color);
		public void Remove (ColorBgra color) => median.Remove (color);

		public ColorBgra GetResult (ColorBgra center, ColorBgra original)
			=> ColorBgra.Lerp (original, median.GetResult (center, original), -0.5f);
	}
}

public sealed class SharpenData : EffectData
{
	[Caption ("Amount")]
	[MinimumValue (1), MaximumValue (20)]
	public int Amount { get; set; } = 2;
}

