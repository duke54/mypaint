using System;
using System.Linq;
using NUnit.Framework;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class MandelbrotTest
{
	private const int MaximumIterations = 200;
	private const double MaximumSquared = 100_000;

	/// <summary>
	/// The calculation of a single position in the simplest way
	/// </summary>
	private static double GetExpected (double r, double i, int factor)
	{
		int count = 0;
		double x = 0;
		double y = 0;
		while (count * factor < MaximumIterations && x * x + y * y < MaximumSquared) {
			(x, y) = (x * x - y * y + r, 2 * x * y + i);
			count++;
		}
		double squared = x * x + y * y;
		return squared < MaximumSquared ? count : count - Math.Log (squared) / Math.Log (MaximumSquared);
	}

	[TestCase (1)]
	[TestCase (3)]
	public void SeveralPositionsHaveTheSameValuesAsSingleOnes (int factor)
	{
		// The number of positions is not a multiple of the number that is calculated at once.
		Random random = new (1);
		double[] r = [.. Enumerable.Range (0, 1003).Select (_ => 3 * random.NextDouble () - 2)];
		double[] i = [.. Enumerable.Range (0, 1003).Select (_ => 2.4 * random.NextDouble () - 1.2)];
		double[] results = new double[r.Length];

		new Mandelbrot (MaximumIterations, MaximumSquared).Compute (r, i, factor, results);

		double[] expected = [.. r.Zip (i, (a, b) => GetExpected (a, b, factor))];
		Assert.That (results, Is.EqualTo (expected).Within (1e-9));
	}
}
