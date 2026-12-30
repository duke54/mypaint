using System;
using System.Collections.Immutable;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Changes each color channel independently, using a table with the new value for every value.
/// The transparency is not changed.
/// </summary>
internal sealed class ColorTables
{
	private readonly ImmutableArray<byte> blue;
	private readonly ImmutableArray<byte> green;
	private readonly ImmutableArray<byte> red;

	private ColorTables (ImmutableArray<byte> blue, ImmutableArray<byte> green, ImmutableArray<byte> red)
	{
		this.blue = blue;
		this.green = green;
		this.red = red;
	}

	/// <summary>
	/// Multiplies the light intensity of each channel.
	/// </summary>
	public static ColorTables FromGains (double blue, double green, double red)
		=> new (CreateTable (blue), CreateTable (green), CreateTable (red));

	private static ImmutableArray<byte> CreateTable (double gain)
	{
		var table = ImmutableArray.CreateBuilder<byte> (256);

		for (int i = 0; i < 256; i++) {
			double intensity = SrgbUtility.ToLinear ((byte) i) * gain;
			table.Add ((byte) Math.Round (255 * SrgbUtility.ToSrgb (Math.Clamp (intensity, 0, 1))));
		}

		return table.MoveToImmutable ();
	}

	public void Apply (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		int width = source.Width;
		ReadOnlySpan<ColorBgra> sourceData = source.GetReadOnlyPixelData ();
		Span<ColorBgra> destinationData = destination.GetPixelData ();

		for (int y = area.Top; y <= area.Bottom; y++) {
			ReadOnlySpan<ColorBgra> sourceRow = sourceData.Slice (y * width + area.Left, area.Width);
			Span<ColorBgra> destinationRow = destinationData.Slice (y * width + area.Left, area.Width);

			for (int x = 0; x < sourceRow.Length; x++) {
				ColorBgra color = sourceRow[x].ToStraightAlpha ();
				destinationRow[x] = ColorBgra.FromBgra (blue[color.B], green[color.G], red[color.R], color.A).ToPremultipliedAlpha ();
			}
		}
	}
}
