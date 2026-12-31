using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// An effect that changes the pixels next to the edge of the selected area.
/// </summary>
public abstract class SelectionEffect<TData> (IServiceProvider services) : OptionsEffect<TData> (services) where TData : EffectData, new()
{
	/// <summary>
	/// The selected pixels are opaque. This can be set by tests.
	/// </summary>
	internal ImageSurface? Mask { get; set; }

	public override string EffectMenuCategory => Translations.GetString ("Selection");

	public override bool IsTileable => false;

	public override Task<bool> Prepare (bool configure)
	{
		Mask = SelectionMask.Create (Workspace.ActiveDocument);
		return Task.FromResult (true);
	}

	public override void Release () => Mask = null;

	private protected delegate void RowAction (ReadOnlySpan<float> distances, ReadOnlySpan<ColorBgra> source, Span<ColorBgra> destination);

	/// <summary>
	/// Draws the effect in rows, for which the distances to the edge of the selection are calculated.
	/// </summary>
	private protected void RenderRows (ImageSurface source, ImageSurface destination, RectangleI area, RowAction action)
	{
		// The pixels outside of the canvas are not selected, so there is an edge at the border.
		RectangleI outer = ObjectShape.AddBorder (area, 1);
		float[] opacity = ObjectShape.GetOpacity (Mask ?? source, outer, cutAtCanvasEdge: true, Threads);
		float[] distances = DistanceMap.GetInnerDistances (opacity, outer.Width, outer.Height, Threads);

		PixelRows.Render (source, destination, area, Threads, (y, sourceRow, destinationRow)
			=> action (distances.AsSpan ((y - outer.Top) * outer.Width + 1, area.Width), sourceRow, destinationRow));
	}

	/// <returns>A value between 0 and 1 that changes slowly at both ends.</returns>
	private protected static float SmoothStep (float value)
	{
		float position = Math.Clamp (value, 0, 1);
		return position * position * (3 - 2 * position);
	}
}
