using System;
using System.Collections.Immutable;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Lets the image look like a photo on a certain kind of film.
/// </summary>
public sealed class FilmEffect (IServiceProvider services) : OptionsEffect<FilmEffect.FilmData> (services)
{
	private readonly ILivePreview live_preview = services.GetService<ILivePreview> ();

	public override string Icon => Resources.Icons.EffectsPhotoFilm;

	public override string Name => Translations.GetString ("Film");

	public override string EffectMenuCategory => Translations.GetString ("Photo");

	/// <summary>
	/// The new value for each value of a channel, and the saturation.
	/// </summary>
	private sealed record Look (ImmutableArray<float> Blue, ImmutableArray<float> Green, ImmutableArray<float> Red, float Saturation);

	private static Look CreateLook (FilmLook look)
	{
		return look switch {
			// Film that was developed with the chemicals for another type of film
			FilmLook.CrossProcessing => new (Table (0.18, 0.85, 1), Table (0, 1, 1.5), Table (-0.05, 1.08, 1.6), 1.2f),
			FilmLook.Faded => new (Table (0.18, 0.86, 0.9), Table (0.13, 0.9, 0.95), Table (0.12, 0.95, 0.95), 0.7f),
			FilmLook.BleachBypass => new (Table (-0.05, 1.03, 1.7), Table (-0.05, 1.03, 1.7), Table (-0.05, 1.03, 1.7), 0.4f),
			FilmLook.Warm => new (Table (0.05, 0.8, 1), Table (0.03, 0.96, 1.1), Table (0.05, 1.05, 1.1), 0.95f),
			FilmLook.Cold => new (Table (0.08, 1.05, 1.1), Table (0.02, 0.98, 1.15), Table (0, 0.9, 1.2), 0.85f),
			FilmLook.BlackAndWhite => new (Table (0, 1, 1.35), Table (0, 1, 1.35), Table (0, 1, 1.35), 0),
			_ => new (Table (0, 1, 1), Table (0, 1, 1), Table (0, 1, 1), 1),
		};

		// The lowest and the highest value, and the slope of the curve between them
		static ImmutableArray<float> Table (double black, double white, double contrast)
		{
			var result = ImmutableArray.CreateBuilder<float> (256);
			for (int i = 0; i < 256; i++) {
				double value = i / 255d;
				double curve = value < 0.5
					? 0.5 * Math.Pow (2 * value, contrast)
					: 1 - 0.5 * Math.Pow (2 - 2 * value, contrast);
				result.Add ((float) (255 * (black + (white - black) * curve)));
			}
			return result.MoveToImmutable ();
		}
	}

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		Look look = GetRenderData (() => CreateLook (Data.Look));
		RectangleI bounds = live_preview.RenderBounds;
		float strength = Data.Strength / 100f;
		float grain = Data.Grain * 0.6f;
		float vignette = Data.Vignette / 100f;
		int barHeight = GetBarHeight (bounds);

		PixelRows.Render (source, destination, area, 1, (y, sourceRow, destinationRow) => {

			if (y - bounds.Top < barHeight || bounds.Bottom - y < barHeight) {
				destinationRow.Fill (ColorBgra.Black);
				return;
			}

			float distanceY = (y - bounds.Top + 0.5f) / bounds.Height * 2 - 1;

			for (int i = 0; i < sourceRow.Length; i++) {

				ColorBgra color = sourceRow[i].ToStraightAlpha ();
				float gray = color.GetIntensityByte ();
				float distanceX = (area.Left + i - bounds.Left + 0.5f) / bounds.Width * 2 - 1;

				float distance = (distanceX * distanceX + distanceY * distanceY) / 2;
				float light = 1 - vignette * distance * distance;

				// The grain is less visible in the brightest and in the darkest parts.
				float noise = grain * (1 - Math.Abs (gray / 127.5f - 1) * 0.7f) * GetNoise (area.Left + i, y);

				destinationRow[i] = ColorBgra.FromBgraClamped (
					Change (color.B, look.Blue), Change (color.G, look.Green), Change (color.R, look.Red),
					color.A).ToPremultipliedAlpha ();

				float Change (byte value, ImmutableArray<float> table)
				{
					int saturated = (int) Math.Clamp (gray + (value - gray) * look.Saturation + 0.5f, 0, 255);
					return (value + (table[saturated] - value) * strength) * light + noise + 0.5f;
				}
			}
		});
	}

	private int GetBarHeight (RectangleI bounds)
	{
		double ratio = Data.Bars switch {
			LetterboxFormat.Wide => 16 / 9d,
			LetterboxFormat.Cinema => 1.85,
			LetterboxFormat.Scope => 2.39,
			_ => 0,
		};

		return ratio == 0 ? 0 : Math.Max (0, (int) Math.Round ((bounds.Height - bounds.Width / ratio) / 2));
	}

	/// <summary>
	/// Returns a random value from -1 to 1, which is always the same for a pixel.
	/// </summary>
	private static float GetNoise (int x, int y)
	{
		uint hash = (uint) (x * 374761393 + y * 668265263);
		hash = (hash ^ (hash >> 13)) * 1274126177;
		hash ^= hash >> 16;

		// The sum of two random values is more often close to 0.
		return ((hash & 0xffff) + (hash >> 16)) / 65535f - 1;
	}

	public enum FilmLook
	{
		[Caption ("Cross Processing")]
		CrossProcessing,

		[Caption ("Faded Colors")]
		Faded,

		[Caption ("Bleach Bypass")]
		BleachBypass,

		[Caption ("Warm Colors")]
		Warm,

		[Caption ("Cold Colors")]
		Cold,

		[Caption ("Black and White")]
		BlackAndWhite,

		[Caption ("Original Colors")]
		Original,
	}

	public enum LetterboxFormat
	{
		None,

		[Caption ("16 : 9")]
		Wide,

		[Caption ("1.85 : 1")]
		Cinema,

		[Caption ("2.39 : 1")]
		Scope,
	}

	public sealed class FilmData : EffectData
	{
		[Caption ("Look")]
		public FilmLook Look { get; set; } = FilmLook.CrossProcessing;

		[Caption ("Strength")]
		[MinimumValue (0), MaximumValue (100)]
		public int Strength { get; set; } = 80;

		[Caption ("Grain")]
		[MinimumValue (0), MaximumValue (100)]
		public int Grain { get; set; } = 15;

		[Caption ("Dark Corners")]
		[MinimumValue (0), MaximumValue (100)]
		public int Vignette { get; set; } = 25;

		[Caption ("Black Bars")]
		public LetterboxFormat Bars { get; set; } = LetterboxFormat.None;
	}
}
