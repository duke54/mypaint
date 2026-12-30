using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// A point of a brush stroke.
/// </summary>
/// <param name="Size">The size of the brush tip as a part of its normal size, for example the pressure of a pen.</param>
internal readonly record struct StrokePoint (PointD Position, double Size)
{
	public static StrokePoint Lerp (StrokePoint start, StrokePoint end, double position)
		=> new (
			new PointD (
				Mathematics.Lerp (start.Position.X, end.Position.X, position),
				Mathematics.Lerp (start.Position.Y, end.Position.Y, position)),
			Mathematics.Lerp (start.Size, end.Size, position));
}
