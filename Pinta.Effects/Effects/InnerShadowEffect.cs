using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Draws the shadow that the edge of the object throws on the object, as if it was cut out of the layer.
/// </summary>
public class InnerShadowEffect : BaseEffect
{
	public override string Icon => Resources.Icons.EffectsObjectInnerShadow;

	public sealed override bool IsTileable => false;

	public override string Name => Translations.GetString ("Inner Shadow");

	public override bool IsConfigurable => true;

	public override string EffectMenuCategory => Translations.GetString ("Object");

	public InnerShadowData Data => (InnerShadowData) EffectData!; // NRT - Set in constructor

	private readonly IChromeService chrome;
	private readonly ISystemService system;
	private readonly IWorkspaceService workspace;
	public InnerShadowEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		system = services.GetService<ISystemService> ();
		workspace = services.GetService<IWorkspaceService> ();
		EffectData = new InnerShadowData ();
	}

	public override Task<bool> LaunchConfiguration ()
		=> chrome.LaunchSimpleEffectDialog (this, workspace);

	/// <summary>
	/// Returns the image whose opaque part has the edge that is changed by this effect.
	/// </summary>
	private protected virtual ImageSurface GetShapeImage (ImageSurface source) => source;

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI roi)
	{
		int width = source.Width;
		int threads = system.RenderThreads;

		RadiansAngle direction = Data.Angle.ToRadians ();
		float offsetX = (float) (Data.Distance * Math.Cos (direction.Radians));
		float offsetY = (float) (-Data.Distance * Math.Sin (direction.Radians));

		RectangleI area = ObjectShape.AddBorder (roi, Data.Radius + Data.Distance + 2);
		float[] shape = ObjectShape.GetOpacity (GetShapeImage (source), area, Data.CanvasEdge, threads);
		BoxBlur.ApplySmooth (shape, area.Width, area.Height, Data.Radius, threads);

		float opacity = (float) (Data.Opacity / 100d * Data.Color.A);
		float blue = (float) Data.Color.B;
		float green = (float) Data.Color.G;
		float red = (float) Data.Color.R;
		bool shadowOnly = Data.ShadowOnly;

		Parallel.For (roi.Top, roi.Bottom + 1, new ParallelOptions { MaxDegreeOfParallelism = threads }, y => {

			ReadOnlySpan<ColorBgra> sourceRow = source.GetReadOnlyPixelData ().Slice (y * width, width);
			Span<ColorBgra> destinationRow = destination.GetPixelData ().Slice (y * width, width);

			for (int x = roi.Left; x <= roi.Right; x++) {

				ColorBgra color = sourceRow[x];
				float strength = opacity * (1 - GetShape (x - offsetX - area.X, y - offsetY - area.Y));

				// The colors are premultiplied. The shadow is only visible on the object.
				float shadow = strength * color.A;
				float remaining = shadowOnly ? 0 : 1 - strength;

				destinationRow[x] = ColorBgra.FromBgraClamped (
					color.B * remaining + blue * shadow + 0.5f,
					color.G * remaining + green * shadow + 0.5f,
					color.R * remaining + red * shadow + 0.5f,
					(shadowOnly ? shadow : color.A) + 0.5f);
			}
		});

		// === Methods ===

		// Interpolates between the four closest pixels.
		float GetShape (float x, float y)
		{
			int left = (int) MathF.Floor (x);
			int top = (int) MathF.Floor (y);
			float right = x - left;
			float bottom = y - top;
			int index = top * area.Width + left;

			return
				(1 - bottom) * ((1 - right) * shape[index] + right * shape[index + 1]) +
				bottom * ((1 - right) * shape[index + area.Width] + right * shape[index + area.Width + 1]);
		}
	}

	public sealed class InnerShadowData : EffectData
	{
		[Caption ("Shadow Radius")]
		[MinimumValue (0), MaximumValue (200)]
		public int Radius { get; set; } = 10;

		[Caption ("Distance")]
		[MinimumValue (0), MaximumValue (200)]
		public int Distance { get; set; } = 5;

		[Caption ("Angle")]
		public DegreesAngle Angle { get; set; } = new (315);

		[Caption ("Opacity")]
		[MinimumValue (0), MaximumValue (100)]
		public int Opacity { get; set; } = 60;

		[Caption ("Color")]
		public Color Color { get; set; } = Color.Black;

		[Caption ("Shadow at Canvas Edge")]
		public bool CanvasEdge { get; set; } = false;

		[Caption ("Only Draw Shadow")]
		public bool ShadowOnly { get; set; } = false;

		[Skip]
		public override bool IsDefault => Opacity == 0 && !ShadowOnly;
	}
}
