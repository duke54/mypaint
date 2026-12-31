using System;
using System.Collections.Immutable;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Replaces the brightness of each pixel by a color of a gradient.
/// </summary>
public sealed class GradientMappingEffect (IServiceProvider services) : OptionsEffect<GradientMappingEffect.GradientMappingData> (services)
{
	public override string Icon => Resources.Icons.AdjustmentsGradientMapping;

	public override string Name => Translations.GetString ("Gradient Mapping");

	private sealed record ColorTable (ImmutableArray<ColorBgra> Colors);

	/// <summary>
	/// Returns a color with straight alpha for each brightness.
	/// </summary>
	private ColorTable CreateTable ()
	{
		Func<double, ColorBgra> getColor;

		if (Data.Source == GradientSource.Preset) {
			ColorGradient<ColorBgra> gradient = GradientHelper.CreateColorGradient (Data.Preset);
			getColor = position => gradient.GetColor (position);
		} else {
			getColor = position => {
				double middle = Data.MiddlePosition / 100d;
				Cairo.Color color = position < middle
					? Cairo.Color.Lerp (Data.DarkColor, Data.MiddleColor, position / middle)
					: Cairo.Color.Lerp (Data.MiddleColor, Data.LightColor, (position - middle) / (1 - middle));
				return color.ToColorBgra ();
			};
		}

		var result = ImmutableArray.CreateBuilder<ColorBgra> (256);
		for (int i = 0; i < 256; i++)
			result.Add (getColor ((Data.Reverse ? 255 - i : i) / 255d));
		return new (result.MoveToImmutable ());
	}

	protected override void Render (ReadOnlySpan<ColorBgra> source, Span<ColorBgra> destination)
	{
		ReadOnlySpan<ColorBgra> table = GetRenderData (CreateTable).Colors.AsSpan ();
		double strength = Data.Strength / 100d;

		for (int i = 0; i < source.Length; i++) {
			ColorBgra original = source[i];
			ColorBgra color = table[original.ToStraightAlpha ().GetIntensityByte ()];
			ColorBgra mapped = color.WithOpacity (original.A);
			destination[i] = ColorBgra.Lerp (original, mapped, strength);
		}
	}

	public enum GradientSource
	{
		[Caption ("Three Colors")]
		Colors,

		[Caption ("Preset Gradient")]
		Preset,
	}

	public sealed class GradientMappingData : EffectData
	{
		[Caption ("Gradient")]
		public GradientSource Source { get; set; } = GradientSource.Colors;

		[Caption ("Dark Color")]
		public Cairo.Color DarkColor { get; set; } = new (0.1, 0.07, 0.3);

		[Caption ("Middle Color")]
		public Cairo.Color MiddleColor { get; set; } = new (0.85, 0.3, 0.35);

		[Caption ("Light Color")]
		public Cairo.Color LightColor { get; set; } = new (1, 0.93, 0.65);

		[Caption ("Position of the Middle Color")]
		[MinimumValue (1), MaximumValue (99)]
		public int MiddlePosition { get; set; } = 50;

		[Caption ("Preset Gradient")]
		public PresetGradients Preset { get; set; } = PresetGradients.BeautifulItaly;

		[Caption ("Reverse")]
		public bool Reverse { get; set; } = false;

		[Caption ("Strength")]
		[MinimumValue (0), MaximumValue (100)]
		public int Strength { get; set; } = 100;
	}
}
