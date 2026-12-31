using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

public sealed class DropShadowEffect : BaseEffect
{
	public override string Icon => Resources.Icons.EffectsObjectDropShadow;

	public sealed override bool IsTileable => false;

	public override string Name => Translations.GetString ("Drop Shadow");

	public override bool IsConfigurable => true;

	public override string EffectMenuCategory => Translations.GetString ("Object");

	public DropShadowData Data => (DropShadowData) EffectData!; // NRT - Set in constructor

	private readonly IChromeService chrome;
	private readonly ISystemService system;
	private readonly IWorkspaceService workspace;
	public DropShadowEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		system = services.GetService<ISystemService> ();
		workspace = services.GetService<IWorkspaceService> ();
		EffectData = new DropShadowData ();
	}

	public override Task<bool> LaunchConfiguration ()
		=> chrome.LaunchSimpleEffectDialog (this, workspace);

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI roi)
	{
		int radius = Data.Radius;
		int sourceWidth = source.Width;
		int threads = system.RenderThreads;
		ParallelOptions options = new () { MaxDegreeOfParallelism = threads };

		RadiansAngle direction = Data.Angle.ToRadians ();
		float offsetX = (float) (Data.Distance * Math.Cos (direction.Radians));
		float offsetY = (float) (-Data.Distance * Math.Sin (direction.Radians));

		// The shadow has the shape of the opaque part of the layer.
		RectangleI area = source.GetSurroundingArea (roi, radius + Data.Distance + 1);
		float[] shadow = new float[area.Width * area.Height];

		Parallel.For (0, area.Height, options, y => {
			ReadOnlySpan<ColorBgra> row = source.GetReadOnlyPixelData ().Slice ((area.Top + y) * sourceWidth + area.Left, area.Width);
			for (int x = 0; x < row.Length; x++)
				shadow[y * area.Width + x] = row[x].A / 255f;
		});

		BoxBlur.ApplySmooth (shadow, area.Width, area.Height, radius, threads);

		float opacity = (float) (Data.Opacity / 100d * Data.Color.A);
		float blue = (float) (255 * Data.Color.B);
		float green = (float) (255 * Data.Color.G);
		float red = (float) (255 * Data.Color.R);
		bool shadowOnly = Data.ShadowOnly;

		Parallel.For (roi.Top, roi.Bottom + 1, options, y => {

			ReadOnlySpan<ColorBgra> sourceRow = source.GetReadOnlyPixelData ().Slice (y * sourceWidth, sourceWidth);
			Span<ColorBgra> destinationRow = destination.GetPixelData ().Slice (y * sourceWidth, sourceWidth);

			for (int x = roi.Left; x <= roi.Right; x++) {

				ColorBgra color = shadowOnly ? ColorBgra.Zero : sourceRow[x];
				float strength = opacity * GetShadow (x - offsetX - area.Left, y - offsetY - area.Top) * (255 - color.A) / 255f;

				// The colors are premultiplied.
				destinationRow[x] = ColorBgra.FromBgraClamped (
					color.B + blue * strength + 0.5f,
					color.G + green * strength + 0.5f,
					color.R + red * strength + 0.5f,
					color.A + 255 * strength + 0.5f);
			}
		});

		// === Methods ===

		// Interpolates between the four closest pixels.
		float GetShadow (float x, float y)
		{
			int left = (int) MathF.Floor (x);
			int top = (int) MathF.Floor (y);
			float right = x - left;
			float bottom = y - top;

			return
				(1 - bottom) * ((1 - right) * GetValue (left, top) + right * GetValue (left + 1, top)) +
				bottom * ((1 - right) * GetValue (left, top + 1) + right * GetValue (left + 1, top + 1));
		}

		float GetValue (int x, int y)
			=> x < 0 || y < 0 || x >= area.Width || y >= area.Height ? 0 : shadow[y * area.Width + x];
	}

	public sealed class DropShadowData : EffectData
	{
		[Caption ("Shadow Radius")]
		[MinimumValue (0), MaximumValue (200)]
		public int Radius { get; set; } = 10;

		[Caption ("Distance")]
		[MinimumValue (0), MaximumValue (200)]
		public int Distance { get; set; } = 10;

		[Caption ("Angle")]
		public DegreesAngle Angle { get; set; } = new (315);

		[Caption ("Opacity")]
		[MinimumValue (0), MaximumValue (100)]
		public int Opacity { get; set; } = 60;

		[Caption ("Color")]
		public Color Color { get; set; } = Color.Black;

		[Caption ("Only Draw Shadow")]
		[Hint ("The shadow is only visible in transparent areas.\nPlace the object on its own layer.")]
		public bool ShadowOnly { get; set; } = false;
	}
}
