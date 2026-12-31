using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Moves rows, columns or blocks of pixels by random distances, like a faulty transmission.
/// </summary>
public sealed class JitterEffect (IServiceProvider services) : OptionsEffect<JitterEffect.JitterData> (services)
{
	public override string Icon => Resources.Icons.EffectsDistortJitter;

	public override string Name => Translations.GetString ("Jitter");

	public override string EffectMenuCategory => Translations.GetString ("Distort");

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		int width = source.Width;
		int height = source.Height;
		int size = Data.Size;
		int distance = Data.Distance;
		int seed = Data.Seed.Value;
		float share = Data.Share / 100f;
		int colorDistance = Data.ColorDistance;

		PixelRows.Render (source, destination, area, 1, (y, _, destinationRow) => {

			ReadOnlySpan<ColorBgra> data = source.GetReadOnlyPixelData ();

			for (int i = 0; i < destinationRow.Length; i++) {

				int x = area.Left + i;
				(int column, int row) = Data.Pattern switch {
					JitterPattern.Rows => (0, y / size),
					JitterPattern.Columns => (x / size, 0),
					_ => (x / size, y / size),
				};

				(int offsetX, int offsetY) = GetOffset (column, row);

				if (colorDistance == 0) {
					destinationRow[i] = GetPixel (data, x + offsetX, y + offsetY);
					continue;
				}

				// The channels are moved to different sides, like in an old television.
				ColorBgra red = GetPixel (data, x + offsetX - colorDistance, y + offsetY);
				ColorBgra green = GetPixel (data, x + offsetX, y + offsetY);
				ColorBgra blue = GetPixel (data, x + offsetX + colorDistance, y + offsetY);
				destinationRow[i] = ColorBgra.FromBgra (blue.B, green.G, red.R, Math.Max (red.A, Math.Max (green.A, blue.A)));
			}
		});

		(int X, int Y) GetOffset (int column, int row)
		{
			uint hash = (uint) PolygonMosaic.HashCode (PolygonMosaic.HashCode (column, row), seed);
			if ((hash & 0xff) >= share * 256)
				return (0, 0);

			int first = (int) ((hash >> 8 & 0xfff) * (2 * distance + 1) >> 12) - distance;
			int second = (int) ((hash >> 20) * (2 * distance + 1) >> 12) - distance;

			return Data.Pattern switch {
				JitterPattern.Rows => (first, 0),
				JitterPattern.Columns => (0, first),
				_ => (first, second),
			};
		}

		// Pixels that leave the image on one side enter it on the other side.
		ColorBgra GetPixel (ReadOnlySpan<ColorBgra> data, int x, int y)
			=> data[Wrap (y, height) * width + Wrap (x, width)];

		static int Wrap (int value, int size)
			=> (value % size + size) % size;
	}

	public enum JitterPattern
	{
		Rows,
		Columns,
		Blocks,
	}

	public sealed class JitterData : EffectData
	{
		[Caption ("Moved Parts")]
		public JitterPattern Pattern { get; set; } = JitterPattern.Rows;

		[Caption ("Size")]
		[MinimumValue (1), MaximumValue (200)]
		public int Size { get; set; } = 4;

		[Caption ("Distance")]
		[MinimumValue (0), MaximumValue (300)]
		public int Distance { get; set; } = 10;

		[Caption ("Number of Moved Parts (Percent)")]
		[MinimumValue (0), MaximumValue (100)]
		public int Share { get; set; } = 100;

		[Caption ("Distance Between the Colors")]
		[MinimumValue (0), MaximumValue (50)]
		public int ColorDistance { get; set; } = 0;

		[Caption ("Seed")]
		public RandomSeed Seed { get; set; } = new (0);
	}
}
