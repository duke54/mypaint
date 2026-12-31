//
// CoreEffectsExtension.cs
//
// Author:
//       Jonathan Pobst <monkey@jpobst.com>
//
// Copyright (c) 2011 Jonathan Pobst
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
using Mono.Addins;
using Pinta.Core;

[assembly: Addin ("DefaultEffects", PintaCore.ApplicationVersion, Category = "Core")]
[assembly: AddinName ("Default Effects")]
[assembly: AddinDescription ("The default adjustments and effects that ship with Pinta")]
[assembly: AddinDependency ("Pinta", PintaCore.ApplicationVersion)]
[assembly: AddinFlags (Mono.Addins.Description.AddinFlags.Hidden | Mono.Addins.Description.AddinFlags.CantUninstall)]

namespace Pinta.Effects;

[Mono.Addins.Extension]
internal sealed class CoreEffectsExtension : IExtension
{
	#region IExtension Members
	public void Initialize ()
	{
		IServiceProvider services = PintaCore.Services;

		// Add the adjustments
		PintaCore.Effects.RegisterAdjustment (new AutoLevelEffect (services));
		PintaCore.Effects.RegisterAdjustment (new BlackAndWhiteEffect (services));
		PintaCore.Effects.RegisterAdjustment (new BlackAndWhitePlusEffect (services));
		PintaCore.Effects.RegisterAdjustment (new BrightnessContrastEffect (services));
		PintaCore.Effects.RegisterAdjustment (new ColorAccentEffect (services));
		PintaCore.Effects.RegisterAdjustment (new ColorBalanceEffect (services));
		PintaCore.Effects.RegisterAdjustment (new ColorMatchEffect (services));
		PintaCore.Effects.RegisterAdjustment (new CombinedAdjustmentsEffect (services));
		PintaCore.Effects.RegisterAdjustment (new CurvesEffect (services));
		PintaCore.Effects.RegisterAdjustment (new ExposureEffect (services));
		PintaCore.Effects.RegisterAdjustment (new GradientMappingEffect (services));
		PintaCore.Effects.RegisterAdjustment (new HighlightsShadowsEffect (services));
		PintaCore.Effects.RegisterAdjustment (new HueSaturationEffect (services));
		PintaCore.Effects.RegisterAdjustment (new HueSaturationPlusEffect (services));
		PintaCore.Effects.RegisterAdjustment (new InvertAlphaEffect (services));
		PintaCore.Effects.RegisterAdjustment (new InvertColorsEffect (services));
		PintaCore.Effects.RegisterAdjustment (new LevelsEffect (services));
		PintaCore.Effects.RegisterAdjustment (new PosterizeEffect (services));
		PintaCore.Effects.RegisterAdjustment (new SepiaEffect (services));
		PintaCore.Effects.RegisterAdjustment (new TemperatureTintEffect (services));
		PintaCore.Effects.RegisterAdjustment (new ThresholdEffect (services));
		PintaCore.Effects.RegisterAdjustment (new TransparencyEffect (services));

		// Add the effects
		PintaCore.Effects.RegisterEffect (new AddNoiseEffect (services));
		PintaCore.Effects.RegisterEffect (new AlignObjectEffect (services));
		PintaCore.Effects.RegisterEffect (new AlphaToGrayEffect (services));
		PintaCore.Effects.RegisterEffect (new ApplyAlphaMaskEffect (services));
		PintaCore.Effects.RegisterEffect (new BevelObjectEffect (services));
		PintaCore.Effects.RegisterEffect (new BevelSelectionEffect (services));
		PintaCore.Effects.RegisterEffect (new BlurSelectionEdgeEffect (services));
		PintaCore.Effects.RegisterEffect (new BulgeEffect (services));
		PintaCore.Effects.RegisterEffect (new CalendarEffect (services));
		PintaCore.Effects.RegisterEffect (new CellsEffect (services));
		PintaCore.Effects.RegisterEffect (new ChartEffect (services));
		PintaCore.Effects.RegisterEffect (new CloudsEffect (services));
		PintaCore.Effects.RegisterEffect (new ColorToTransparencyEffect (services));
		PintaCore.Effects.RegisterEffect (new ComplementaryColorsEffect (services));
		PintaCore.Effects.RegisterEffect (new ContentAwareFillEffect (services));
		PintaCore.Effects.RegisterEffect (new CrystalizeEffect (services));
		PintaCore.Effects.RegisterEffect (new DentsEffect (services));
		PintaCore.Effects.RegisterEffect (new DimensionsEffect (services));
		PintaCore.Effects.RegisterEffect (new DitheringEffect (services));
		PintaCore.Effects.RegisterEffect (new DreamEffect (services));
		PintaCore.Effects.RegisterEffect (new DropShadowEffect (services));
		PintaCore.Effects.RegisterEffect (new EdgeDetectEffect (services));
		PintaCore.Effects.RegisterEffect (new EmbossEffect (services));
		PintaCore.Effects.RegisterEffect (new FeatherSelectionEffect (services));
		PintaCore.Effects.RegisterEffect (new FillFromClipboardEffect (services));
		PintaCore.Effects.RegisterEffect (new FillFromFileEffect (services));
		PintaCore.Effects.RegisterEffect (new FilmEffect (services));
		PintaCore.Effects.RegisterEffect (new FlamesEffect (services));
		PintaCore.Effects.RegisterEffect (new FourColorGradientEffect (services));
		PintaCore.Effects.RegisterEffect (new FragmentEffect (services));
		PintaCore.Effects.RegisterEffect (new FrostedGlassEffect (services));
		PintaCore.Effects.RegisterEffect (new GaussianBlurEffect (services));
		PintaCore.Effects.RegisterEffect (new GaussianBlurPlusEffect (services));
		PintaCore.Effects.RegisterEffect (new GlowEffect (services));
		PintaCore.Effects.RegisterEffect (new FeatherEffect (services));
		PintaCore.Effects.RegisterEffect (new GrayToAlphaEffect (services));
		PintaCore.Effects.RegisterEffect (new GridEffect (services));
		PintaCore.Effects.RegisterEffect (new HalftoneEffect (services));
		PintaCore.Effects.RegisterEffect (new InnerShadowEffect (services));
		PintaCore.Effects.RegisterEffect (new InnerShadowSelectionEffect (services));
		PintaCore.Effects.RegisterEffect (new JitterEffect (services));
		PintaCore.Effects.RegisterEffect (new LightRaysEffect (services));
		PintaCore.Effects.RegisterEffect (new LinocutEffect (services));
		PintaCore.Effects.RegisterEffect (new MemeMakerEffect (services));
		PintaCore.Effects.RegisterEffect (new MetallizeEffect (services));
		PintaCore.Effects.RegisterEffect (new MorphologyEffect (services));
		PintaCore.Effects.RegisterEffect (new MosaicEffect (services));
		PintaCore.Effects.RegisterEffect (new ObjectTrailEffect (services));
		PintaCore.Effects.RegisterEffect (new OrderedDitherEffect (services));
		PintaCore.Effects.RegisterEffect (new OutlineObjectEffect (services));
		PintaCore.Effects.RegisterEffect (new InkSketchEffect (services));
		PintaCore.Effects.RegisterEffect (new JuliaFractalEffect (services));
		PintaCore.Effects.RegisterEffect (new MandelbrotFractalEffect (services));
		PintaCore.Effects.RegisterEffect (new MedianEffect (services));
		PintaCore.Effects.RegisterEffect (new MotionBlurEffect (services));
		PintaCore.Effects.RegisterEffect (new OilPaintingEffect (services));
		PintaCore.Effects.RegisterEffect (new OutlineEdgeEffect (services));
		PintaCore.Effects.RegisterEffect (new OutlineSelectionEffect (services));
		PintaCore.Effects.RegisterEffect (new PastelEffect (services));
		PintaCore.Effects.RegisterEffect (new PencilSketchEffect (services));
		PintaCore.Effects.RegisterEffect (new PerspectiveEffect (services));
		PintaCore.Effects.RegisterEffect (new PixelateEffect (services));
		PintaCore.Effects.RegisterEffect (new PointillismEffect (services));
		PintaCore.Effects.RegisterEffect (new PolarInversionEffect (services));
		PintaCore.Effects.RegisterEffect (new PolygonEffect (services));
		PintaCore.Effects.RegisterEffect (new RadialBlurEffect (services));
		PintaCore.Effects.RegisterEffect (new RandomShapesEffect (services));
		PintaCore.Effects.RegisterEffect (new RedEyeRemoveEffect (services));
		PintaCore.Effects.RegisterEffect (new ReduceNoiseEffect (services));
		PintaCore.Effects.RegisterEffect (new ReliefEffect (services));
		PintaCore.Effects.RegisterEffect (new RemoveDustEffect (services));
		PintaCore.Effects.RegisterEffect (new SeamCarvingEffect (services));
		PintaCore.Effects.RegisterEffect (new SeamlessTextureEffect (services));
		PintaCore.Effects.RegisterEffect (new Shape3DEffect (services));
		PintaCore.Effects.RegisterEffect (new ShapedTextEffect (services));
		PintaCore.Effects.RegisterEffect (new SharpenEffect (services));
		PintaCore.Effects.RegisterEffect (new SharpenLandscapeEffect (services));
		PintaCore.Effects.RegisterEffect (new SketchBlurEffect (services));
		PintaCore.Effects.RegisterEffect (new SmoothEdgesEffect (services));
		PintaCore.Effects.RegisterEffect (new SoftenPortraitEffect (services));
		PintaCore.Effects.RegisterEffect (new SpherizeEffect (services));
		PintaCore.Effects.RegisterEffect (new SquareBlurEffect (services));
		PintaCore.Effects.RegisterEffect (new StainedGlassEffect (services));
		PintaCore.Effects.RegisterEffect (new StraightenEffect (services));
		PintaCore.Effects.RegisterEffect (new SurfaceBlurEffect (services));
		PintaCore.Effects.RegisterEffect (new SwapChannelsEffect (services));
		PintaCore.Effects.RegisterEffect (new TileEffect (services));
		PintaCore.Effects.RegisterEffect (new TurbulenceEffect (services));
		PintaCore.Effects.RegisterEffect (new TwistEffect (services));
		PintaCore.Effects.RegisterEffect (new UnfocusEffect (services));
		PintaCore.Effects.RegisterEffect (new VignetteEffect (services));
		PintaCore.Effects.RegisterEffect (new VignettePlusEffect (services));
		PintaCore.Effects.RegisterEffect (new VoronoiDiagramEffect (services));
		PintaCore.Effects.RegisterEffect (new WaterReflectionEffect (services));
		PintaCore.Effects.RegisterEffect (new WavesEffect (services));
		PintaCore.Effects.RegisterEffect (new ZoomBlurEffect (services));
	}

	public void Uninitialize ()
	{
		// Remove the adjustments
		PintaCore.Effects.UnregisterInstanceOfAdjustment<AutoLevelEffect> ();
		PintaCore.Effects.UnregisterInstanceOfAdjustment<BlackAndWhiteEffect> ();
		PintaCore.Effects.UnregisterInstanceOfAdjustment<BlackAndWhitePlusEffect> ();
		PintaCore.Effects.UnregisterInstanceOfAdjustment<BrightnessContrastEffect> ();
		PintaCore.Effects.UnregisterInstanceOfAdjustment<ColorAccentEffect> ();
		PintaCore.Effects.UnregisterInstanceOfAdjustment<ColorBalanceEffect> ();
		PintaCore.Effects.UnregisterInstanceOfAdjustment<ColorMatchEffect> ();
		PintaCore.Effects.UnregisterInstanceOfAdjustment<CombinedAdjustmentsEffect> ();
		PintaCore.Effects.UnregisterInstanceOfAdjustment<CurvesEffect> ();
		PintaCore.Effects.UnregisterInstanceOfAdjustment<ExposureEffect> ();
		PintaCore.Effects.UnregisterInstanceOfAdjustment<GradientMappingEffect> ();
		PintaCore.Effects.UnregisterInstanceOfAdjustment<HighlightsShadowsEffect> ();
		PintaCore.Effects.UnregisterInstanceOfAdjustment<HueSaturationEffect> ();
		PintaCore.Effects.UnregisterInstanceOfAdjustment<HueSaturationPlusEffect> ();
		PintaCore.Effects.UnregisterInstanceOfAdjustment<InvertAlphaEffect> ();
		PintaCore.Effects.UnregisterInstanceOfAdjustment<InvertColorsEffect> ();
		PintaCore.Effects.UnregisterInstanceOfAdjustment<LevelsEffect> ();
		PintaCore.Effects.UnregisterInstanceOfAdjustment<PosterizeEffect> ();
		PintaCore.Effects.UnregisterInstanceOfAdjustment<SepiaEffect> ();
		PintaCore.Effects.UnregisterInstanceOfAdjustment<TemperatureTintEffect> ();
		PintaCore.Effects.UnregisterInstanceOfAdjustment<ThresholdEffect> ();
		PintaCore.Effects.UnregisterInstanceOfAdjustment<TransparencyEffect> ();

		// Remove the effects
		PintaCore.Effects.UnregisterInstanceOfEffect<AddNoiseEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<AlignObjectEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<AlphaToGrayEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<ApplyAlphaMaskEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<BevelObjectEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<BevelSelectionEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<BlurSelectionEdgeEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<BulgeEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<CalendarEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<CellsEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<ChartEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<CloudsEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<ColorToTransparencyEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<ComplementaryColorsEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<ContentAwareFillEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<CrystalizeEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<DentsEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<DimensionsEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<DitheringEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<DreamEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<DropShadowEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<EdgeDetectEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<EmbossEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<FeatherSelectionEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<FillFromClipboardEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<FillFromFileEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<FilmEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<FlamesEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<FourColorGradientEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<FragmentEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<FrostedGlassEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<GaussianBlurEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<GaussianBlurPlusEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<GlowEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<FeatherEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<GrayToAlphaEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<GridEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<HalftoneEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<InnerShadowEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<InnerShadowSelectionEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<JitterEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<LightRaysEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<LinocutEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<MemeMakerEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<MetallizeEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<MorphologyEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<MosaicEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<ObjectTrailEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<OrderedDitherEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<OutlineObjectEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<InkSketchEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<JuliaFractalEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<MandelbrotFractalEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<MedianEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<MotionBlurEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<OilPaintingEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<OutlineEdgeEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<OutlineSelectionEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<PastelEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<PencilSketchEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<PerspectiveEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<PixelateEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<PointillismEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<PolarInversionEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<PolygonEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<RadialBlurEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<RandomShapesEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<RedEyeRemoveEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<ReduceNoiseEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<ReliefEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<RemoveDustEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<SeamCarvingEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<SeamlessTextureEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<Shape3DEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<ShapedTextEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<SharpenEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<SharpenLandscapeEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<SketchBlurEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<SmoothEdgesEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<SoftenPortraitEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<SpherizeEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<SquareBlurEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<StainedGlassEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<StraightenEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<SurfaceBlurEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<SwapChannelsEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<TileEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<TurbulenceEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<TwistEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<UnfocusEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<VignetteEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<VignettePlusEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<VoronoiDiagramEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<WaterReflectionEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<WavesEffect> ();
		PintaCore.Effects.UnregisterInstanceOfEffect<ZoomBlurEffect> ();
	}
	#endregion
}
