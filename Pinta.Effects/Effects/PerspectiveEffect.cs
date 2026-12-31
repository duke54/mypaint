using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Moves the corners of the image, or straightens an area that was photographed from the side.
/// </summary>
public sealed class PerspectiveEffect (IServiceProvider services) : OptionsEffect<PerspectiveEffect.PerspectiveData> (services)
{
	public override string Icon => Resources.Icons.EffectsDistortPerspective;

	public override string Name => Translations.GetString ("Perspective");

	public override string EffectMenuCategory => Translations.GetString ("Distort");

	/// <summary>
	/// Converts positions of the result to positions of the source. Both are fractions of the image size.
	/// </summary>
	private Projection? CreateProjection ()
	{
		Projection toCorners = Projection.FromUnitSquare (Data.Corners);
		return Data.Mode == PerspectiveMode.MoveCorners ? toCorners.Invert () : toCorners;
	}

	private sealed record Settings (Projection? Projection);

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		if (Data.Corners == Quadrilateral.Full) {
			source.CopyArea (destination, area);
			return;
		}

		Projection? projection = GetRenderData (() => new Settings (CreateProjection ())).Projection;
		int width = source.Width;
		int height = source.Height;
		int quality = Data.Quality;

		PixelRows.Render (source, destination, area, 1, (y, _, destinationRow) => {

			ReadOnlySpan<ColorBgra> data = source.GetReadOnlyPixelData ();
			Span<ColorBgra> samples = stackalloc ColorBgra[quality * quality];

			for (int i = 0; i < destinationRow.Length; i++) {
				for (int j = 0; j < samples.Length; j++) {

					double x = area.Left + i + (j % quality + 0.5) / quality;
					double sampleY = y + (j / quality + 0.5) / quality;

					// The projection does not exist if the corners are on one line.
					samples[j] = projection?.Transform (new (x / width, sampleY / height)) is PointD { X: >= 0 and <= 1, Y: >= 0 and <= 1 } position
						? source.GetBilinearSampleClamped (data, width, height, (float) (position.X * width - 0.5), (float) (position.Y * height - 0.5))
						: ColorBgra.Transparent;
				}

				destinationRow[i] = ColorBgra.Blend (samples);
			}
		});
	}

	public enum PerspectiveMode
	{
		[Caption ("Move the Corners of the Image")]
		MoveCorners,

		[Caption ("Straighten the Marked Area")]
		Straighten,
	}

	public sealed class PerspectiveData : EffectData
	{
		[Caption ("Mode")]
		public PerspectiveMode Mode { get; set; } = PerspectiveMode.MoveCorners;

		[Caption ("Corners")]
		[Hint ("The corners can be moved with the mouse, also to positions outside of the image.")]
		public Quadrilateral Corners { get; set; } = Quadrilateral.Full;

		[Caption ("Quality")]
		[MinimumValue (1), MaximumValue (4)]
		public int Quality { get; set; } = 2;
	}
}
