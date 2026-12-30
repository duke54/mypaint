using System;
using System.ComponentModel;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Moves the pixels like waves.
/// </summary>
public sealed class WavesEffect : BaseEffect
{
	public override string Icon => Resources.Icons.EffectsDistortWaves;

	public sealed override bool IsTileable => true;

	public override string Name => Translations.GetString ("Waves");

	public override bool IsConfigurable => true;

	public override string EffectMenuCategory => Translations.GetString ("Distort");

	public WavesData Data => (WavesData) EffectData!; // NRT - Set in constructor

	private readonly IChromeService chrome;
	private readonly ILivePreview live_preview;
	private readonly IPaletteService palette;
	private readonly IWorkspaceService workspace;
	public WavesEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		live_preview = services.GetService<ILivePreview> ();
		palette = services.GetService<IPaletteService> ();
		workspace = services.GetService<IWorkspaceService> ();
		EffectData = new WavesData ();
	}

	public override Task<bool> LaunchConfiguration ()
		=> chrome.LaunchSimpleEffectDialog (this, workspace);

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI roi)
	{
		WavesData data = Data;
		RectangleI bounds = live_preview.RenderBounds;
		Warp.Settings settings = Warp.CreateSettings (data, bounds, palette);

		Span<ColorBgra> destinationData = destination.GetPixelData ();
		ReadOnlySpan<ColorBgra> sourceData = source.GetReadOnlyPixelData ();

		double phase = data.Phase.Degrees / 360;
		double damping = data.Damping / 100d * 5 / settings.defaultRadius;
		double angle = data.Angle.ToRadians ().Radians;
		PointD forward = new (Math.Cos (angle), -Math.Sin (angle));
		PointD sideways = new (-forward.Y, forward.X);

		foreach (var pixel in Tiling.GeneratePixelOffsets (roi, source.GetSize ()))
			destinationData[pixel.memoryOffset] = Warp.GetPixelColor (
				settings,
				InverseTransform,
				source,
				sourceData[pixel.memoryOffset],
				pixel);

		PointD InverseTransform (Warp.Settings settings, PointD position)
			=> position - GetOffset (position);

		PointD GetOffset (PointD position)
		{
			double x = position.X * forward.X + position.Y * forward.Y;
			double y = position.X * sideways.X + position.Y * sideways.Y;

			switch (data.Pattern) {

				case WavesPattern.Linear:
					return sideways.Scaled (GetWave (x / data.Wavelength));

				case WavesPattern.LinearSqueeze:
					return forward.Scaled (GetWave (x / data.Wavelength));

				case WavesPattern.Crossed:
					return sideways.Scaled (GetWave (x / data.Wavelength)) + forward.Scaled (GetWave (y / data.Wavelength));

				case WavesPattern.SquareRings: {
						bool isHorizontal = Math.Abs (x) > Math.Abs (y);
						double distance = Math.Max (Math.Abs (x), Math.Abs (y));
						PointD direction = isHorizontal ? forward.Scaled (Math.Sign (x)) : sideways.Scaled (Math.Sign (y));
						return direction.Scaled (GetDampedWave (distance / data.Wavelength, distance));
					}

				case WavesPattern.DiamondRings: {
						double distance = (Math.Abs (x) + Math.Abs (y)) * Math.Sqrt (0.5);
						PointD direction = forward.Scaled (Math.Sign (x) * Math.Sqrt (0.5)) + sideways.Scaled (Math.Sign (y) * Math.Sqrt (0.5));
						return direction.Scaled (GetDampedWave (distance / data.Wavelength, distance));
					}

				case WavesPattern.FromEdges: {
						double left = position.X + settings.centerOffset.X - bounds.Left;
						double top = position.Y + settings.centerOffset.Y - bounds.Top;
						double right = bounds.Width - left;
						double bottom = bounds.Height - top;
						double distance = Math.Min (Math.Min (left, right), Math.Min (top, bottom));
						PointD direction =
							distance == left ? new (1, 0)
							: distance == right ? new (-1, 0)
							: distance == top ? new (0, 1)
							: new (0, -1);
						return direction.Scaled (GetDampedWave (distance / data.Wavelength, distance));
					}
			}

			// Patterns around the center
			double radius = position.Magnitude ();
			if (radius == 0)
				return PointD.Zero;

			PointD outward = position.Scaled (1 / radius);
			double turn = Math.Atan2 (y, x) / (2 * Math.PI);

			// The rays meet in the center, where large waves would look like noise.
			double centerStrength = data.Amplitude > 0 ? Math.Min (1, radius / (4d * data.Amplitude)) : 0;

			return data.Pattern switch {
				WavesPattern.Radial => outward.Scaled (GetDampedWave (radius / data.Wavelength, radius)),
				WavesPattern.Tangential => new PointD (-outward.Y, outward.X).Scaled (GetDampedWave (radius / data.Wavelength, radius)),
				WavesPattern.Angular => outward.Scaled (GetWave (turn * data.Lobes) * centerStrength),
				WavesPattern.Spiral => outward.Scaled (GetDampedWave (radius / data.Wavelength + turn * data.Lobes, radius) * centerStrength),
				_ => throw new InvalidEnumArgumentException (nameof (data.Pattern), (int) data.Pattern, typeof (WavesPattern)),
			};
		}

		double GetWave (double position)
			=> data.Amplitude * GetWaveform (data.Waveform, position - phase);

		double GetDampedWave (double position, double distance)
			=> GetWave (position) * Math.Exp (-damping * distance);
	}

	/// <param name="position">The position in the wave. The wave is repeated after 1.</param>
	/// <returns>A value from -1 to 1</returns>
	private static double GetWaveform (WavesWaveform waveform, double position)
	{
		position -= Math.Floor (position);
		double sine = Math.Sin (2 * Math.PI * position);

		switch (waveform) {
			case WavesWaveform.Sine:
				return sine;
			case WavesWaveform.Triangle:
				return 1 - 4 * Math.Abs ((position + 0.75) % 1 - 0.5);
			case WavesWaveform.Sawtooth:
				return 2 * ((position + 0.5) % 1) - 1;
			case WavesWaveform.Square:
				return position < 0.5 ? 1 : -1;
			case WavesWaveform.Semicircle:
				double x = 4 * (position % 0.5) - 1;
				return Math.Sqrt (Math.Max (0, 1 - x * x)) * (position < 0.5 ? 1 : -1);
			case WavesWaveform.SteppedSine:
				return Math.Round (3 * sine) / 3;
			case WavesWaveform.Harmonics:
				return (sine + Math.Sin (4 * Math.PI * position) / 2 + Math.Sin (6 * Math.PI * position) / 3) / 1.5;
			default:
				throw new InvalidEnumArgumentException (nameof (waveform), (int) waveform, typeof (WavesWaveform));
		}
	}

	public sealed class WavesData : EffectData, Warp.IEffectData
	{
		[Caption ("Pattern")]
		public WavesPattern Pattern { get; set; } = WavesPattern.Linear;

		[Caption ("Waveform")]
		public WavesWaveform Waveform { get; set; } = WavesWaveform.Sine;

		[Caption ("Wavelength")]
		[MinimumValue (2), MaximumValue (500)]
		public int Wavelength { get; set; } = 60;

		[Caption ("Amplitude")]
		[MinimumValue (0), MaximumValue (200)]
		public int Amplitude { get; set; } = 10;

		// Translators: The number of waves around the center, for angular and spiral patterns
		[Caption ("Lobes")]
		[MinimumValue (1), MaximumValue (50)]
		public int Lobes { get; set; } = 8;

		[Caption ("Damping")]
		[MinimumValue (0), MaximumValue (100)]
		public int Damping { get; set; } = 0;

		[Caption ("Angle")]
		public DegreesAngle Angle { get; set; } = new (0);

		[Caption ("Phase")]
		public DegreesAngle Phase { get; set; } = new (0);

		[Caption ("Center")]
		public CenterOffset<double> CenterOffset { get; set; }

		[Caption ("Edge Behavior")]
		public EdgeBehavior EdgeBehavior { get; set; } = EdgeBehavior.Reflect;

		[Caption ("Quality")]
		[MinimumValue (1), MaximumValue (5)]
		public int Quality { get; set; } = 2;

		[Skip]
		public override bool IsDefault => Amplitude == 0;
	}

	public enum WavesPattern
	{
		[Caption ("Linear")] Linear,
		[Caption ("Linear Squeeze")] LinearSqueeze,
		[Caption ("Crossed")] Crossed,
		[Caption ("Radial")] Radial,
		[Caption ("Tangential")] Tangential,
		[Caption ("Angular")] Angular,
		[Caption ("Spiral")] Spiral,
		[Caption ("Square Rings")] SquareRings,
		[Caption ("Diamond Rings")] DiamondRings,
		[Caption ("From Edges")] FromEdges,
	}

	public enum WavesWaveform
	{
		[Caption ("Sine")] Sine,
		[Caption ("Triangle")] Triangle,
		[Caption ("Sawtooth")] Sawtooth,
		[Caption ("Square")] Square,
		[Caption ("Semicircle")] Semicircle,
		[Caption ("Stepped Sine")] SteppedSine,
		[Caption ("Harmonics")] Harmonics,
	}
}
