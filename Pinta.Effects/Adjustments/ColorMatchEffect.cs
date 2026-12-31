using System;
using System.Numerics;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Changes the colors so that their average and their variation are the same as in another image.
/// </summary>
/// <remarks>
/// The method is described in "Color Transfer between Images" by E. Reinhard and others (2001).
/// </remarks>
public sealed class ColorMatchEffect (IServiceProvider services) : OptionsEffect<ColorMatchEffect.ColorMatchData> (services)
{
	public override string Icon => Resources.Icons.AdjustmentsColorMatch;

	public override string Name => Translations.GetString ("Color Match");

	/// <summary>
	/// The average color, and the typical distance from it.
	/// </summary>
	private sealed record Statistics (Vector3 Mean, Vector3 Deviation);

	private Statistics? clipboard;
	private Statistics? layer_below;
	private Statistics? all_layers;

	public override async Task<bool> Prepare (bool configure)
	{
		ReferenceImages images = await ReferenceImages.CreateAsync (Workspace);
		using ImageSurface flattened = Workspace.ActiveDocument.GetFlattenedImage ();

		SetReferences (images.Clipboard, images.LayerBelow, flattened);
		images.Clipboard?.Dispose ();

		if (GetReference () is null)
			Data.Source = clipboard is not null ? ColorSource.Clipboard : ColorSource.AllLayers;

		return true;
	}

	internal void SetReferences (ImageSurface? clipboardImage, ImageSurface? layerBelow, ImageSurface? allLayers)
	{
		clipboard = GetStatistics (clipboardImage);
		layer_below = GetStatistics (layerBelow);
		all_layers = GetStatistics (allLayers);
	}

	private Statistics? GetReference ()
		=> Data.Source switch {
			ColorSource.Clipboard => clipboard,
			ColorSource.LayerBelow => layer_below,
			_ => all_layers,
		};

	/// <returns>Null if the image is completely transparent</returns>
	private static Statistics? GetStatistics (ImageSurface? image)
	{
		// This number of pixels is enough for an average.
		const int MAX_SAMPLES = 100_000;

		if (image is null)
			return null;

		RectangleI bounds = image.GetBounds ();
		int width = image.Width;
		int step = Math.Max (1, (int) Math.Sqrt (bounds.Width * (double) bounds.Height / MAX_SAMPLES));
		ReadOnlySpan<ColorBgra> data = image.GetReadOnlyPixelData ();

		double weights = 0;
		Vector3 sum = Vector3.Zero;
		Vector3 squares = Vector3.Zero;

		for (int y = bounds.Top; y <= bounds.Bottom; y += step) {
			for (int x = bounds.Left; x <= bounds.Right; x += step) {
				ColorBgra color = data[y * width + x];
				if (color.A == 0)
					continue;

				float weight = color.A / 255f;
				Vector3 lab = OklabColor.FromStraight (color.ToStraightAlpha ());
				weights += weight;
				sum += weight * lab;
				squares += weight * lab * lab;
			}
		}

		if (weights == 0)
			return null;

		Vector3 mean = sum / (float) weights;
		Vector3 variance = Vector3.Max (Vector3.Zero, squares / (float) weights - mean * mean);
		return new (mean, Vector3.SquareRoot (variance));
	}

	/// <summary>
	/// The formula for each color component: factor * (color - Center) + Target
	/// </summary>
	private sealed record Conversion (Vector3 Center, Vector3 Factor, Vector3 Target);

	private Conversion CreateConversion (ImageSurface source)
	{
		// A nearly uniform image would otherwise be changed to extreme colors.
		const float MAX_FACTOR = 4;

		Statistics current = GetStatistics (source) ?? new (Vector3.Zero, Vector3.Zero);
		Statistics target = GetReference () ?? current;

		Vector3 factor = Vector3.Min (new (MAX_FACTOR), target.Deviation / Vector3.Max (new (0.001f), current.Deviation));

		if (Data.KeepBrightness)
			return new (current.Mean, factor with { X = 1 }, target.Mean with { X = current.Mean.X });

		return new (current.Mean, factor, target.Mean);
	}

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		Conversion conversion = GetRenderData (() => CreateConversion (source));
		double strength = Data.Strength / 100d;

		PixelRows.Render (source, destination, area, 1, (_, sourceRow, destinationRow) => {
			for (int i = 0; i < sourceRow.Length; i++) {
				ColorBgra color = sourceRow[i];
				Vector3 lab = OklabColor.FromStraight (color.ToStraightAlpha ());
				Vector3 changed = conversion.Factor * (lab - conversion.Center) + conversion.Target;
				destinationRow[i] = ColorBgra.Lerp (color, OklabColor.ToStraight (changed, color.A).ToPremultipliedAlpha (), strength);
			}
		});
	}

	public enum ColorSource
	{
		[Caption ("Image in Clipboard")]
		Clipboard,

		[Caption ("Layer Below")]
		LayerBelow,

		[Caption ("All Layers Together")]
		AllLayers,
	}

	public sealed class ColorMatchData : EffectData
	{
		[Caption ("Use the Colors of")]
		[Hint ("If this image does not exist, nothing is changed.")]
		public ColorSource Source { get; set; } = ColorSource.Clipboard;

		[Caption ("Strength")]
		[MinimumValue (0), MaximumValue (100)]
		public int Strength { get; set; } = 100;

		[Caption ("Keep Brightness")]
		public bool KeepBrightness { get; set; } = false;
	}
}
