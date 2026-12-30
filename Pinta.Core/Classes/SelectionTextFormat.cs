using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using ClipperLib;

namespace Pinta.Core;

/// <summary>
/// Converts the outline of a selection to text and back, so that selections can be copied
/// to other images and programs.
/// <remarks>
/// This is the format that is described in the documentation of paint.net. It is a JSON object with
/// a list of polygons, and every polygon is written as "x1,y1,x2,y2,...". For example:
/// { "polygonList": [ "3,4,9,4,9,19,3,19,3,4" ] }
/// </remarks>
/// </summary>
public static class SelectionTextFormat
{
	private const string PolygonListKey = "polygonList";

	/// <summary>
	/// Coordinates beyond this value can't belong to an image, and are not accepted.
	/// </summary>
	private const double MaximumCoordinate = 1_000_000;

	private static readonly JsonSerializerOptions serializer_options = new () { WriteIndented = true };

	public static string Serialize (IEnumerable<IReadOnlyList<IntPoint>> polygons)
	{
		Dictionary<string, string[]> content = new () {
			[PolygonListKey] = [.. polygons.Where (p => p.Count > 2).Select (SerializePolygon)]
		};

		return JsonSerializer.Serialize (content, serializer_options);
	}

	private static string SerializePolygon (IReadOnlyList<IntPoint> polygon)
	{
		IEnumerable<IntPoint> points = polygon;

		// The first point is repeated at the end of a polygon.
		if (polygon[0] != polygon[^1])
			points = points.Append (polygon[0]);

		return string.Join (
			',',
			points
			.Select (DocumentSelection.GetPosition)
			.Select (p => string.Create (CultureInfo.InvariantCulture, $"{p.X:0.####},{p.Y:0.####}")));
	}

	/// <returns>The polygons, or null if the text does not describe a selection.</returns>
	public static List<List<IntPoint>>? Parse (string? text)
	{
		if (string.IsNullOrWhiteSpace (text))
			return null;

		try {
			using JsonDocument json = JsonDocument.Parse (text);

			if (json.RootElement.ValueKind != JsonValueKind.Object ||
			    !json.RootElement.TryGetProperty (PolygonListKey, out JsonElement list) ||
			    list.ValueKind != JsonValueKind.Array)
				return null;

			List<List<IntPoint>> polygons = [];

			foreach (JsonElement element in list.EnumerateArray ()) {
				if (element.ValueKind != JsonValueKind.String || ParsePolygon (element.GetString ()!) is not List<IntPoint> polygon)
					return null;

				polygons.Add (polygon);
			}

			return polygons.Count > 0 ? polygons : null;

		} catch (JsonException) {
			return null;
		}
	}

	private static List<IntPoint>? ParsePolygon (string text)
	{
		string[] values = text.Split (',');

		// At least three points are needed to enclose an area.
		if (values.Length < 6 || values.Length % 2 != 0)
			return null;

		List<IntPoint> polygon = new (values.Length / 2);

		for (int i = 0; i < values.Length; i += 2) {
			if (ParseCoordinate (values[i]) is not double x || ParseCoordinate (values[i + 1]) is not double y)
				return null;

			polygon.Add (DocumentSelection.CreatePolygonPoint (x, y));
		}

		return polygon;
	}

	private static double? ParseCoordinate (string text)
	{
		if (!double.TryParse (text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
			return null;

		// The comparison is also false for values that are not a number.
		return Math.Abs (value) <= MaximumCoordinate ? value : null;
	}
}
