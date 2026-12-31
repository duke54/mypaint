using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cairo;
using ClipperLib;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// Converts texts and shapes to JSON and back, so that they can be edited again after an image has been saved.
/// </summary>
/// <remarks>
/// Image files contain the names of the properties of <see cref="TextDrawing"/>, <see cref="ShapeDrawing"/>, and the types in them.
/// If one of them is renamed or added, the texts and shapes in older files should still be readable.
/// </remarks>
internal static class LayerObjectFormat
{
	private static readonly JsonSerializerOptions options = new () {
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		IgnoreReadOnlyProperties = true, // They are calculated from the other ones.
		RespectNullableAnnotations = true,
		Converters = {
			new JsonStringEnumConverter (namingPolicy: null, allowIntegerValues: false),
			new PointIConverter (),
			new PointDConverter (),
			new ColorConverter (),
			new SelectionConverter (),
			new TextContentConverter (),
			new ShapeConverter (),
			new ShapeSegmentConverter (),
		},
	};

	public static string Serialize<TObject> (TObject layerObject) where TObject : class, ILayerObject<TObject>
		=> JsonSerializer.Serialize (layerObject, options);

	/// <returns>The object, or null if the text is not valid.</returns>
	public static TObject? Parse<TObject> (string text) where TObject : class, ILayerObject<TObject>
	{
		try {
			return
				JsonSerializer.Deserialize<TObject> (text, options) is TObject result && result.IsValid ()
				? result
				: null;
		} catch (JsonException) {
			return null;
		}
	}

	/// <summary>
	/// Writes a value as a short list of numbers.
	/// </summary>
	private abstract class NumbersConverter<T, TNumber> : JsonConverter<T>
	{
		protected abstract TNumber[] ToNumbers (T value);

		/// <returns>Whether the count of the numbers is correct.</returns>
		protected abstract bool TryCreate (TNumber[] numbers, [NotNullWhen (true)] out T? value);

		public override T Read (ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
			=> JsonSerializer.Deserialize<TNumber[]> (ref reader, options) is TNumber[] numbers && TryCreate (numbers, out T? result)
			? result
			: throw new JsonException ();

		public override void Write (Utf8JsonWriter writer, T value, JsonSerializerOptions options)
			=> JsonSerializer.Serialize (writer, ToNumbers (value), options);
	}

	private sealed class PointIConverter : NumbersConverter<PointI, int>
	{
		protected override int[] ToNumbers (PointI value)
			=> [value.X, value.Y];

		protected override bool TryCreate (int[] numbers, out PointI value)
		{
			value = numbers is [int x, int y] ? new (x, y) : default;
			return numbers.Length == 2;
		}
	}

	private sealed class PointDConverter : NumbersConverter<PointD, double>
	{
		protected override double[] ToNumbers (PointD value)
			=> [value.X, value.Y];

		protected override bool TryCreate (double[] numbers, out PointD value)
		{
			value = numbers is [double x, double y] ? new (x, y) : default;
			return numbers.Length == 2;
		}
	}

	private sealed class ColorConverter : NumbersConverter<Color, double>
	{
		protected override double[] ToNumbers (Color value)
			=> [value.R, value.G, value.B, value.A];

		protected override bool TryCreate (double[] numbers, out Color value)
		{
			value = numbers is [double r, double g, double b, double a] ? new (r, g, b, a) : default;
			return numbers.Length == 4 && Array.TrueForAll (numbers, number => number is >= 0 and <= 1);
		}
	}

	/// <summary>
	/// A line consists of its end point, and a curve of three points.
	/// </summary>
	private sealed class ShapeSegmentConverter : NumbersConverter<ShapeSegment, double>
	{
		protected override double[] ToNumbers (ShapeSegment value)
			=> value.IsCurve
			? [value.Control1.X, value.Control1.Y, value.Control2.X, value.Control2.Y, value.End.X, value.End.Y]
			: [value.End.X, value.End.Y];

		protected override bool TryCreate (double[] n, out ShapeSegment value)
		{
			value = n.Length switch {
				2 => ShapeSegment.Line (new (n[0], n[1])),
				6 => ShapeSegment.Curve (new (n[0], n[1]), new (n[2], n[3]), new (n[4], n[5])),
				_ => default,
			};

			return n.Length is 2 or 6;
		}
	}

	private sealed class SelectionConverter : JsonConverter<DocumentSelection>
	{
		public override DocumentSelection Read (ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
		{
			long[][] polygons = JsonSerializer.Deserialize<long[][]> (ref reader, options) ?? throw new JsonException ();

			if (Array.Exists (polygons, polygon => polygon is null || polygon.Length % 2 != 0))
				throw new JsonException ();

			return DocumentSelection.FromPolygons (
				[.. polygons.Select (polygon => polygon.Chunk (2).Select (p => new IntPoint (p[0], p[1])).ToList ())]);
		}

		public override void Write (Utf8JsonWriter writer, DocumentSelection value, JsonSerializerOptions options)
			=> JsonSerializer.Serialize (
				writer,
				value.SelectionPolygons.Select (polygon => polygon.SelectMany (p => new long[] { p.X, p.Y })),
				options);
	}

	private sealed class TextContentConverter : JsonConverter<TextContent>
	{
		public override TextContent Read (ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
		{
			TextRun[] runs = JsonSerializer.Deserialize<TextRun[]> (ref reader, options) ?? throw new JsonException ();

			if (Array.Exists (runs, run => run is null))
				throw new JsonException ();

			return TextContent.Create (runs);
		}

		public override void Write (Utf8JsonWriter writer, TextContent value, JsonSerializerOptions options)
			=> JsonSerializer.Serialize (writer, value.Runs, options);
	}

	/// <summary>
	/// The shapes of the application are identified by their ID. A shape file of the user doesn't have to exist on every
	/// computer, so its outline is stored, too.
	/// </summary>
	private sealed class ShapeConverter : JsonConverter<ShapeDefinition>
	{
		private sealed record CustomShape (string Id, string Name, FillRule FillRule, ImmutableArray<ShapeFigure> Figures);

		public override ShapeDefinition Read (ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
		{
			if (reader.TokenType == JsonTokenType.String) {
				string? id = reader.GetString ();
				return BuiltInShapes.All.FirstOrDefault (shape => shape.Id == id) ?? throw new JsonException ();
			}

			if (JsonSerializer.Deserialize<CustomShape> (ref reader, options) is not { Figures.IsDefaultOrEmpty: false } custom
				|| custom.Figures.Any (figure => figure is null || figure.Segments.IsDefault))
				throw new JsonException ();

			return new ShapeDefinition (custom.Id, custom.Name, ShapeCategory.Custom, new ShapePath (custom.Figures, custom.FillRule));
		}

		public override void Write (Utf8JsonWriter writer, ShapeDefinition value, JsonSerializerOptions options)
		{
			if (value.Category == ShapeCategory.Custom && value.Path is ShapePath path)
				JsonSerializer.Serialize (writer, new CustomShape (value.Id, value.Name, path.FillRule, path.Figures), options);
			else
				writer.WriteStringValue (value.Id);
		}
	}
}
