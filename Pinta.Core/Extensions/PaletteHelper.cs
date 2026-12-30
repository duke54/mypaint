using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Cairo;

namespace Pinta.Core;

public static class PaletteHelper
{
	public static Palette CreateDefault ()
	{
		return new (EnumerateDefaultColors ());
	}

	public static void Save (this Palette palette, Gio.File file, IPaletteSaver saver)
	{
		saver.Save (palette.Colors, file);
	}

	public static void LoadDefault (this Palette palette)
	{
		palette.Load (EnumerateDefaultColors ());
	}

	public static void Load (this Palette palette, PaletteFormatManager paletteFormats, Gio.File file)
	{
		List<Color> loadedColors = LoadColorsFromFile (paletteFormats, file);
		palette.Load (loadedColors);
	}

	private static List<Color> LoadColorsFromFile (PaletteFormatManager paletteFormats, Gio.File file)
	{
		var loader = paletteFormats.GetFormatByFilename (file.GetDisplayName ())?.Loader;

		if (loader != null)
			return loader.Load (file);

		StringBuilder errors = new ();

		// Not a recognized extension, so attempt all formats
		foreach (var format in paletteFormats.Formats.Where (f => !f.IsWriteOnly ())) {
			try {
				var loaded_colors = format.Loader.Load (file);
				if (loaded_colors != null)
					return loaded_colors;
			} catch (Exception e) {
				// Record errors in case none of the formats work.
				errors.AppendLine ($"Failed to load palette as {format.Filter.Name}:");
				errors.Append (e.ToString ());
				errors.AppendLine ();
			}
		}

		throw new PaletteLoadException (
			file.GetParseName (),
			errors.ToString ());
	}

	private const int DEFAULT_COLUMNS = 16;

	/// <summary>
	/// The opaque colors of the default palette, with two columns for shades of gray and one column for each hue.
	/// </summary>
	private static readonly ImmutableArray<uint> default_colors = [
		0x000000, 0x404040, 0xFF0000, 0xFF6A00, 0xFFD800, 0xB6FF00, 0x4CFF00, 0x00FF21,
		0x00FF90, 0x00FFFF, 0x0094FF, 0x0026FF, 0x4800FF, 0xB200FF, 0xFF00DC, 0xFF006E,

		0xFFFFFF, 0x808080, 0x7F0000, 0x7F3300, 0x7F6A00, 0x5B7F00, 0x267F00, 0x007F0E,
		0x007F46, 0x007F7F, 0x004A7F, 0x00137F, 0x21007F, 0x57007F, 0x7F006E, 0x7F0037,

		0xA0A0A0, 0x303030, 0xFF7F7F, 0xFFB27F, 0xFFE97F, 0xDAFF7F, 0xA5FF7F, 0x7FFF8E,
		0x7FFFC5, 0x7FFFFF, 0x7FC9FF, 0x7F92FF, 0xA17FFF, 0xD67FFF, 0xFF7FED, 0xFF7FB6,

		0xC0C0C0, 0x606060, 0x7F3F3F, 0x7F593F, 0x7F743F, 0x6D7F3F, 0x527F3F, 0x3F7F47,
		0x3F7F62, 0x3F7F7F, 0x3F647F, 0x3F497F, 0x503F7F, 0x6B3F7F, 0x7F3F76, 0x7F3F5B,
	];

	/// <summary>
	/// The default palette of the versions before 0.3.0.
	/// </summary>
	private static readonly ImmutableArray<uint> former_default_colors = [
		0xFFFFFF, 0x000000, 0xA0A0A0, 0x808080, 0x404040, 0x303030, 0xFF0000, 0xFF7F7F,
		0xFF6A00, 0xFFB27F, 0xFFD800, 0xFFE97F, 0xB6FF00, 0xDAFF7F, 0x4CFF00, 0xA5FF7F,
		0x00FF21, 0x7FFF8E, 0x00FF90, 0x7FFFC5, 0x00FFFF, 0x7FFFFF, 0x0094FF, 0x7FC9FF,
		0x0026FF, 0x7F92FF, 0x4800FF, 0xA17FFF, 0xB200FF, 0xD67FFF, 0xFF00DC, 0xFF7FED,
		0xFF006E, 0xFF7FB6,
	];

	/// <summary>
	/// The first two rows are repeated at the end with translucent colors.
	/// </summary>
	public static IEnumerable<Color> EnumerateDefaultColors ()
	{
		IEnumerable<Color> opaque = default_colors.Select (FromRgb);

		IEnumerable<Color> translucent =
			default_colors
			.Take (2 * DEFAULT_COLUMNS)
			.Select (rgb => FromRgb (rgb) with { A = 128 / 255.0 });

		return opaque.Concat (translucent);
	}

	internal static bool IsFormerDefault (this Palette palette)
		=> palette.Colors
			.Select (color => color.ToColorBgra ())
			.SequenceEqual (EnumerateFormerDefaultColors ().Select (color => color.ToColorBgra ()));

	internal static IEnumerable<Color> EnumerateFormerDefaultColors ()
		=> former_default_colors.Select (FromRgb);

	private static Color FromRgb (uint value)
		=> new (
			((value >> 16) & 0xFF) / 255.0,
			((value >> 8) & 0xFF) / 255.0,
			(value & 0xFF) / 255.0);
}
