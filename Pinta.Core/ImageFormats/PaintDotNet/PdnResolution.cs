using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace Pinta.Core;

/// <summary>
/// The resolution of a .pdn file consists of three EXIF entries in the metadata.
/// </summary>
internal static class PdnResolution
{
	private const string KEY_PREFIX = "$exif.tag";

	private const int TAG_X_RESOLUTION = 282;
	private const int TAG_Y_RESOLUTION = 283;
	private const int TAG_RESOLUTION_UNIT = 296;

	private const int TYPE_SHORT = 3;
	private const int TYPE_RATIONAL = 5;

	private const int UNIT_INCH = 2;
	private const int UNIT_CENTIMETER = 3;

	public static ImageResolution? Read (IEnumerable<KeyValuePair<string, string>> metadata)
	{
		double? value = null;
		LengthUnit? unit = LengthUnit.Inch;

		foreach (var (key, entry) in metadata) {

			byte[] data = GetData (key, entry, out int? tag);

			if (tag == TAG_X_RESOLUTION && data.Length >= 8)
				value = BinaryPrimitives.ReadUInt32LittleEndian (data) / (double) BinaryPrimitives.ReadUInt32LittleEndian (data.AsSpan (4));

			if (tag == TAG_RESOLUTION_UNIT && data.Length >= 2)
				unit = BinaryPrimitives.ReadUInt16LittleEndian (data) switch {
					UNIT_INCH => LengthUnit.Inch,
					UNIT_CENTIMETER => LengthUnit.Centimeter,
					_ => null,
				};
		}

		return value is double v && unit is LengthUnit u && new ImageResolution (v, u) is { IsValid: true } result ? result : null;
	}

	public static ImmutableArray<KeyValuePair<string, string>> Write (ImmutableArray<KeyValuePair<string, string>> metadata, ImageResolution resolution)
	{
		List<KeyValuePair<string, string>> result = [..
			metadata.Where (item => {
				GetData (item.Key, item.Value, out int? tag);
				return tag is not (TAG_X_RESOLUTION or TAG_Y_RESOLUTION or TAG_RESOLUTION_UNIT);
			})];

		byte[] unit = new byte[2];
		BinaryPrimitives.WriteUInt16LittleEndian (unit, resolution.Unit == LengthUnit.Inch ? (ushort) UNIT_INCH : (ushort) UNIT_CENTIMETER);

		byte[] rational = new byte[8];
		var (numerator, denominator) = ImageFileResolution.GetRational (resolution.Value);
		BinaryPrimitives.WriteUInt32LittleEndian (rational, numerator);
		BinaryPrimitives.WriteUInt32LittleEndian (rational.AsSpan (4), denominator);

		Add (TAG_RESOLUTION_UNIT, TYPE_SHORT, unit);
		Add (TAG_X_RESOLUTION, TYPE_RATIONAL, rational);
		Add (TAG_Y_RESOLUTION, TYPE_RATIONAL, rational);

		return [.. result];

		void Add (int tag, int type, byte[] data)
		{
			int number = 0;
			while (result.Any (item => item.Key == KEY_PREFIX + number))
				number++;

			result.Add (new (
				KEY_PREFIX + number,
				$"<exif id=\"{tag}\" len=\"{data.Length}\" type=\"{type}\" value=\"{Convert.ToBase64String (data)}\" />"));
		}
	}

	private static byte[] GetData (string key, string entry, out int? tag)
	{
		tag = null;

		if (!key.StartsWith (KEY_PREFIX, StringComparison.Ordinal))
			return [];

		try {
			XElement element = XElement.Parse (entry);
			tag = (int?) element.Attribute ("id");
			return Convert.FromBase64String ((string?) element.Attribute ("value") ?? "");
		} catch (Exception e) when (e is XmlException or FormatException or OverflowException) {
			return [];
		}
	}
}
