using System;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Draws a trail behind the object, as if it was moving.
/// </summary>
public sealed class ObjectTrailEffect (IServiceProvider services) : OptionsEffect<ObjectTrailEffect.ObjectTrailData> (services)
{
	public override string Icon => Resources.Icons.EffectsObjectTrail;

	public override string Name => Translations.GetString ("Object Trail");

	public override string EffectMenuCategory => Translations.GetString ("Object");

	/// <summary>
	/// The pixels of the source that can be seen in the trail.
	/// </summary>
	/// <param name="OffsetsX">The horizontal distance to the pixel of each step.</param>
	/// <param name="OffsetsY">The vertical distance to the pixel of each step.</param>
	/// <param name="Columns">The steps that reach the object, for each column of the image.</param>
	/// <param name="Rows">The steps that reach the object, for each row of the image.</param>
	private sealed record Steps (int[] OffsetsX, int[] OffsetsY, (int First, int Last)[] Columns, (int First, int Last)[] Rows);

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		int width = source.Width;
		int length = Data.Length;
		Steps steps = GetRenderData (() => CreateSteps (source));

		float opacity = Data.Opacity / 100f;
		float fading = Data.Fading / 100f;
		ColorBgra? trailColor = Data.UseColor ? Data.Color.ToColorBgra () : null;

		PixelRows.Render (source, destination, area, 1, (y, sourceRow, destinationRow) => {

			ReadOnlySpan<ColorBgra> data = source.GetReadOnlyPixelData ();
			(int firstOfRow, int lastOfRow) = steps.Rows[y];

			for (int i = 0; i < sourceRow.Length; i++) {

				ColorBgra result = Data.OnlyTrail ? ColorBgra.Transparent : sourceRow[i];

				int position = y * width + area.Left + i;
				(int firstOfColumn, int lastOfColumn) = steps.Columns[area.Left + i];
				int last = Math.Min (lastOfRow, lastOfColumn);

				for (int step = Math.Max (firstOfRow, firstOfColumn); step <= last && result.A < 255; step++) {

					ColorBgra color = data[position + steps.OffsetsY[step] * width + steps.OffsetsX[step]];
					if (color.A == 0)
						continue;

					if (trailColor is ColorBgra replacement)
						color = replacement.WithOpacity (color.A);

					float strength = opacity * (1 - fading * step / length);
					ColorBgra trail = color.WithOpacity (strength);
					result = result.DrawnOn (trail);

					// Only the closest opaque pixel is visible. The ones behind it belong to an older position.
					if (color.A == 255)
						break;
				}

				destinationRow[i] = result;
			}
		});
	}

	private Steps CreateSteps (ImageSurface source)
	{
		// The trail points to the chosen direction, so its pixels come from the opposite one.
		RadiansAngle direction = Data.Angle.ToRadians ();
		double stepX = -Math.Cos (direction.Radians);
		double stepY = Math.Sin (direction.Radians);

		int[] offsetsX = new int[Data.Length + 1];
		int[] offsetsY = new int[Data.Length + 1];
		for (int step = 0; step <= Data.Length; step++) {
			offsetsX[step] = (int) Math.Round (step * stepX);
			offsetsY[step] = (int) Math.Round (step * stepY);
		}

		bool isBackgroundTransparent = source.GetReadOnlyPixelData ()[0].A == 0;
		RectangleI bounds = isBackgroundTransparent ? Utility.GetObjectBounds (source) : source.GetBounds ();

		return new (
			offsetsX,
			offsetsY,
			GetRanges (source.Width, offsetsX, bounds.X, bounds.X + bounds.Width),
			GetRanges (source.Height, offsetsY, bounds.Y, bounds.Y + bounds.Height));

		// The offsets only grow or only shrink, so the steps that reach the object follow each other.
		static (int First, int Last)[] GetRanges (int size, int[] offsets, int start, int end)
		{
			var ranges = new (int First, int Last)[size];

			for (int position = 0; position < size; position++) {

				int first = 1;
				while (first < offsets.Length && !IsInside (position + offsets[first]))
					first++;

				int last = first;
				while (last < offsets.Length && IsInside (position + offsets[last]))
					last++;

				ranges[position] = (first, last - 1);
			}

			return ranges;

			bool IsInside (int value) => value >= start && value < end;
		}
	}

	public sealed class ObjectTrailData : EffectData
	{
		[Caption ("Length")]
		[MinimumValue (1), MaximumValue (1000)]
		public int Length { get; set; } = 80;

		[Caption ("Angle")]
		public DegreesAngle Angle { get; set; } = new (180);

		[Caption ("Opacity")]
		[MinimumValue (0), MaximumValue (100)]
		public int Opacity { get; set; } = 80;

		[Caption ("Fading")]
		[MinimumValue (0), MaximumValue (100)]
		public int Fading { get; set; } = 100;

		[Caption ("Use One Color for the Trail")]
		public bool UseColor { get; set; } = false;

		[Caption ("Color")]
		public Color Color { get; set; } = Color.Black;

		[Caption ("Only Draw the Trail")]
		public bool OnlyTrail { get; set; } = false;
	}
}
