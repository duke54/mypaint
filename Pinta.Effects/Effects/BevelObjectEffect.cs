using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Lets the object look raised, by lighting the edges that face the light and darkening the other ones.
/// </summary>
public class BevelObjectEffect : BaseEffect
{
	public override string Icon => Resources.Icons.EffectsObjectBevel;

	public sealed override bool IsTileable => false;

	public override string Name => Translations.GetString ("Bevel Object");

	public override bool IsConfigurable => true;

	public override string EffectMenuCategory => Translations.GetString ("Object");

	public BevelObjectData Data => (BevelObjectData) EffectData!; // NRT - Set in constructor

	private readonly IChromeService chrome;
	private readonly ISystemService system;
	private readonly IWorkspaceService workspace;
	public BevelObjectEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		system = services.GetService<ISystemService> ();
		workspace = services.GetService<IWorkspaceService> ();
		EffectData = new BevelObjectData ();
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
		int bevelWidth = Data.Width;

		// The blurred shape is used as the height of the surface. Its slope is largest at the edge
		// of the object, and there is no slope if the edge is further away than the bevel width.
		RectangleI area = ObjectShape.AddBorder (roi, bevelWidth + 2);
		float[] heights = ObjectShape.GetOpacity (GetShapeImage (source), area, Data.CanvasEdge, threads);
		BoxBlur.ApplySmooth (heights, area.Width, area.Height, bevelWidth, threads);

		// The slope at a straight edge should be 1 for every width.
		float scale = GetSlopeScale (bevelWidth);

		// The angle is the direction from which the light comes.
		RadiansAngle direction = Data.Angle.ToRadians ();
		float lightX = (float) Math.Cos (direction.Radians) * scale;
		float lightY = (float) -Math.Sin (direction.Radians) * scale;

		float strength = Data.Strength / 100f;
		Color highlight = Data.HighlightColor;
		Color shadow = Data.ShadowColor;

		Parallel.For (roi.Top, roi.Bottom + 1, new ParallelOptions { MaxDegreeOfParallelism = threads }, y => {

			ReadOnlySpan<ColorBgra> sourceRow = source.GetReadOnlyPixelData ().Slice (y * width, width);
			Span<ColorBgra> destinationRow = destination.GetPixelData ().Slice (y * width, width);

			for (int x = roi.Left; x <= roi.Right; x++) {

				int index = (y - area.Y) * area.Width + x - area.X;
				float slopeX = (heights[index + 1] - heights[index - 1]) / 2;
				float slopeY = (heights[index + area.Width] - heights[index - area.Width]) / 2;

				// The surface faces the light if it rises in the opposite direction.
				float light = -(slopeX * lightX + slopeY * lightY);

				Color light_color = light > 0 ? highlight : shadow;
				float amount = Math.Min (1, MathF.Abs (light)) * strength * (float) light_color.A;

				// The colors are premultiplied.
				ColorBgra color = sourceRow[x];
				float added = amount * color.A;

				destinationRow[x] = ColorBgra.FromBgraClamped (
					color.B * (1 - amount) + (float) light_color.B * added + 0.5f,
					color.G * (1 - amount) + (float) light_color.G * added + 0.5f,
					color.R * (1 - amount) + (float) light_color.R * added + 0.5f,
					color.A);
			}
		});
	}

	/// <summary>
	/// Returns the reciprocal of the slope that a straight edge has after the blur.
	/// </summary>
	private static float GetSlopeScale (int radius)
	{
		int length = 2 * radius + 7;
		float[] edge = new float[length];
		edge.AsSpan (length / 2).Fill (1);
		BoxBlur.ApplySmooth (edge, length, 1, radius, threads: 1);

		float maximum = 0;
		for (int i = 1; i < length - 1; i++)
			maximum = Math.Max (maximum, (edge[i + 1] - edge[i - 1]) / 2);
		return 1 / maximum;
	}

	public sealed class BevelObjectData : EffectData
	{
		[Caption ("Bevel Width")]
		[MinimumValue (1), MaximumValue (200)]
		public int Width { get; set; } = 10;

		[Caption ("Strength")]
		[MinimumValue (0), MaximumValue (100)]
		public int Strength { get; set; } = 60;

		[Caption ("Light Angle")]
		public DegreesAngle Angle { get; set; } = new (135);

		[Caption ("Highlight Color")]
		public Color HighlightColor { get; set; } = Color.White;

		[Caption ("Shadow Color")]
		public Color ShadowColor { get; set; } = Color.Black;

		[Caption ("Bevel at Canvas Edge")]
		public bool CanvasEdge { get; set; } = false;

		[Skip]
		public override bool IsDefault => Strength == 0;
	}
}
