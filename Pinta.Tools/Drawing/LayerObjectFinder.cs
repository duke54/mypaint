using System.Collections.Generic;
using Cairo;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// A text or a shape that belongs to a layer of an image.
/// </summary>
/// <param name="VisibleArea">The area with all visible pixels of the layer.</param>
internal sealed record PlacedLayerObject<TObject> (UserLayer Layer, int LayerIndex, TObject Object, RectangleI VisibleArea);

/// <summary>
/// Finds the texts and shapes that can be edited again.
/// </summary>
internal static class LayerObjectFinder
{
	/// <summary>
	/// Finds the objects from the top to the bottom. The search ends at a layer that covers all lower ones at the given point.
	/// It depends on the caller whether an object is close enough to the point.
	/// </summary>
	public static IEnumerable<PlacedLayerObject<TObject>> Find<TObject> (IReadOnlyList<UserLayer> layers, PointI point)
		where TObject : class, ILayerObject<TObject>
	{
		for (int i = layers.Count - 1; i >= 0; i--) {

			UserLayer layer = layers[i];

			if (layer.Hidden || layer.Opacity == 0)
				continue;

			if (layer.FindContent () is LayerContentMatch match
				&& match.Content.Kind == TObject.Kind
				&& LayerObjectFormat.Parse<TObject> (match.Content.Data) is TObject found) {

				// The user can change the blend mode in the properties of the layer.
				yield return new (layer, i, found.Place (match.Offset, layer.BlendMode), match.VisibleArea);
			}

			if (CoversLowerLayers (layer, point))
				yield break;
		}
	}

	private static bool CoversLowerLayers (UserLayer layer, PointI point)
		=> layer.Opacity == 1
		&& layer.BlendMode == BlendMode.Normal
		&& layer.Surface.GetBounds ().Contains (point)
		&& layer.Surface.GetColorBgra (point).A == 255;

	/// <summary>
	/// Whether a layer has visible pixels around a point.
	/// </summary>
	public static bool HasPixelsNear (ImageSurface surface, PointI point, int distance)
	{
		RectangleI bounds = surface.GetBounds ();
		RectangleI area = new RectangleI (point.X, point.Y, 1, 1).Inflated (distance, distance).Intersect (bounds);

		if (area.IsEmpty)
			return false;

		var pixels = surface.GetReadOnlyPixelData ();

		for (int y = area.Top; y <= area.Bottom; y++)
			foreach (ColorBgra pixel in pixels.Slice (y * bounds.Width + area.Left, area.Width))
				if (pixel.A > 0)
					return true;

		return false;
	}
}
