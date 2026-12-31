using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Pinta.Core;

public sealed class Mandelbrot
{
	private readonly double max_squared;
	private readonly double inv_log_max;
	private readonly int max_iterations;
	public Mandelbrot (int maxIterations, double maxSquared)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero (maxIterations);
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual (maxSquared, 1);
		max_iterations = maxIterations;
		max_squared = maxSquared;
		inv_log_max = 1.0 / Math.Log (maxSquared);
	}

	/// <summary>
	/// Calculates the values of several positions at the same time.
	/// </summary>
	/// <param name="r">The real parts of the positions</param>
	/// <param name="i">The imaginary parts of the positions</param>
	/// <param name="results">
	/// The number of steps until a position leaves the set, with a fractional part for smooth colors.
	/// For positions that don't leave the set, this is the largest number of steps.
	/// </param>
	public void Compute (ReadOnlySpan<double> r, ReadOnlySpan<double> i, int factor, Span<double> results)
	{
		ArgumentOutOfRangeException.ThrowIfNotEqual (i.Length, r.Length);
		ArgumentOutOfRangeException.ThrowIfLessThan (results.Length, r.Length);

		int size = GROUPS * Vector<double>.Count;
		int steps = (max_iterations + factor - 1) / factor;

		Span<double> partR = stackalloc double[size];
		Span<double> partI = stackalloc double[size];
		Span<int> indices = stackalloc int[size];
		int count = 0;

		for (int index = 0; index < r.Length; index++) {

			if (IsInside (r[index], i[index])) {
				results[index] = steps;
				continue;
			}

			partR[count] = r[index];
			partI[count] = i[index];
			indices[count] = index;
			count++;

			if (count == size) {
				ComputePart (partR, partI, steps, indices, results);
				count = 0;
			}
		}

		if (count == 0)
			return;

		// Fill the unused places with a position that needs no more steps than the other ones.
		partR[count..].Fill (partR[0]);
		partI[count..].Fill (partI[0]);
		indices[count..].Fill (indices[0]);
		ComputePart (partR, partI, steps, indices, results);
	}

	/// <summary>
	/// The processor can start the next calculation before the previous one has finished, if these are independent.
	/// For this reason, several vectors take turns.
	/// </summary>
	private const int GROUPS = 4;

	/// <returns>
	/// Whether a position is in one of the two largest parts of the set, for which all steps would be needed.
	/// </returns>
	private static bool IsInside (double r, double i)
	{
		double squaredI = i * i;

		double shifted = r - 0.25;
		double q = shifted * shifted + squaredI;
		if (q * (q + shifted) < 0.25 * squaredI)
			return true;

		return (r + 1) * (r + 1) + squaredI < 0.0625;
	}

	private void ComputePart (ReadOnlySpan<double> partR, ReadOnlySpan<double> partI, int steps, ReadOnlySpan<int> indices, Span<double> results)
	{
		Vector<double> limit = new (max_squared);
		Positions a = new (partR, partI, 0);
		Positions b = new (partR, partI, 1);
		Positions c = new (partR, partI, 2);
		Positions d = new (partR, partI, 3);

		for (int step = 0; step < steps; step++) {

			Vector<long> active = a.Advance (limit) | b.Advance (limit) | c.Advance (limit) | d.Advance (limit);

			if (active == Vector<long>.Zero)
				break;
		}

		ReadOnlySpan<Positions> all = [a, b, c, d];

		for (int part = 0; part < indices.Length; part++) {
			Positions group = all[part / Vector<double>.Count];
			double squared = group.Squared[part % Vector<double>.Count];
			double count = group.Count[part % Vector<double>.Count];
			results[indices[part]] = squared < max_squared ? steps : count - Math.Log (squared) * inv_log_max;
		}
	}

	private struct Positions
	{
		private readonly Vector<double> r;
		private readonly Vector<double> i;
		private Vector<double> x;
		private Vector<double> y;

		public Vector<double> Squared { get; private set; }
		public Vector<double> Count { get; private set; }

		public Positions (ReadOnlySpan<double> partR, ReadOnlySpan<double> partI, int group)
		{
			r = new (partR[(group * Vector<double>.Count)..]);
			i = new (partI[(group * Vector<double>.Count)..]);
		}

		/// <returns>The positions that had not left the set before this step</returns>
		[MethodImpl (MethodImplOptions.AggressiveInlining)]
		public Vector<long> Advance (Vector<double> limit)
		{
			Vector<long> active = Vector.LessThan (Squared, limit);

			Vector<double> nextX = x * x - y * y + r;
			Vector<double> nextY = 2 * x * y + i;

			// Positions that have left the set keep their last value.
			x = Vector.ConditionalSelect (active, nextX, x);
			y = Vector.ConditionalSelect (active, nextY, y);
			Squared = x * x + y * y;
			Count = Vector.ConditionalSelect (active, Count + Vector<double>.One, Count);

			return active;
		}
	}
}
