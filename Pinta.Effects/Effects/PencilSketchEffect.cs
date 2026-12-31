/////////////////////////////////////////////////////////////////////////////////
// Paint.NET                                                                   //
// Copyright (C) dotPDN LLC, Rick Brewster, Tom Jackson, and contributors.     //
// Portions Copyright (C) Microsoft Corporation. All Rights Reserved.          //
// See license-pdn.txt for full licensing and attribution details.             //
//                                                                             //
// Ported to Pinta by: Jonathan Pobst <monkey@jpobst.com>                      //
/////////////////////////////////////////////////////////////////////////////////

using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

public sealed class PencilSketchEffect : BaseEffect
{
	private readonly UnaryPixelOps.Desaturate desaturate_op;
	private readonly InvertColorsEffect invert_effect;
	private readonly UserBlendOps.ColorDodgeBlendOp color_dodge_op;

	public override string Icon => Resources.Icons.EffectsArtisticPencilSketch;

	// The blur uses several threads itself.
	public sealed override bool IsTileable => false;

	public override string Name => Translations.GetString ("Pencil Sketch");

	public override bool IsConfigurable => true;

	public override string EffectMenuCategory => Translations.GetString ("Artistic");

	public PencilSketchData Data => (PencilSketchData) EffectData!;  // NRT - Set in constructor

	private readonly IChromeService chrome;
	private readonly ISystemService system;
	private readonly IWorkspaceService workspace;
	public PencilSketchEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		system = services.GetService<ISystemService> ();
		workspace = services.GetService<IWorkspaceService> ();

		EffectData = new PencilSketchData ();

		desaturate_op = new UnaryPixelOps.Desaturate ();
		invert_effect = new InvertColorsEffect (services);
		color_dodge_op = new UserBlendOps.ColorDodgeBlendOp ();
	}

	public override Task<bool> LaunchConfiguration ()
		=> chrome.LaunchSimpleEffectDialog (this, workspace);

	#region Algorithm Code Ported From PDN
	public override void Render (ImageSurface src, ImageSurface dest, ReadOnlySpan<RectangleI> rois)
	{
		foreach (RectangleI roi in rois) {
			GaussianBlur.Render (src, dest, roi, Data.PencilTipSize, Data.PencilTipSize, system.RenderThreads);

			ParallelAreas.ForRows (roi, system.RenderThreads, part => {
				invert_effect.Render (dest, dest, [part]);
				desaturate_op.Apply (dest, dest, [part]);
				ApplyDodge (src, dest, part);
			});
		}
	}

	private void ApplyDodge (ImageSurface src, ImageSurface dest, RectangleI roi)
	{
		var dst_data = dest.GetPixelData ();
		var src_data = src.GetReadOnlyPixelData ();

		Size canvasSize = src.GetSize ();

		foreach (var pixel in Tiling.GeneratePixelOffsets (roi, canvasSize)) {
			ColorBgra srcGrey = desaturate_op.Apply (src_data[pixel.memoryOffset]);
			dst_data[pixel.memoryOffset] = color_dodge_op.Apply (srcGrey, dst_data[pixel.memoryOffset]);
		}
	}
	#endregion

	public sealed class PencilSketchData : EffectData
	{
		[Caption ("Pencil Tip Size")]
		[MinimumValue (1), MaximumValue (20)]
		public int PencilTipSize { get; set; } = 2;

		[Caption ("Color Range")]
		[MinimumValue (-20), MaximumValue (20)]
		public int ColorRange { get; set; } = 0;
	}
}
