using NUnit.Framework;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class ScrollTests
{
	// The image has a length of 1000, of which 400 are visible.
	[TestCase (0, 50, 0, 50, TestName = "Scrolls forward")]
	[TestCase (590, 50, 0, 600, TestName = "Stops at the end of the image")]
	[TestCase (30, -50, 0, 0, TestName = "Stops at the start of the image")]
	[TestCase (790, 50, 200, 800, TestName = "Stops at the end of the image with overscroll")]
	[TestCase (230, -50, 200, 200, TestName = "Stops at the start of the image with overscroll")]
	[TestCase (900, 50, 200, 900, TestName = "Does not jump back from the empty space at the end")]
	[TestCase (100, -50, 200, 100, TestName = "Does not jump back from the empty space at the start")]
	[TestCase (300, 0, 0, 300, TestName = "Does not move without a delta")]
	public void ScrollWithinImage (double current, int delta, int margin, double expected)
	{
		double result = DocumentWorkspace.GetScrollValueWithinImage (current, delta, margin, viewLength: 1000, pageSize: 400);
		Assert.That (result, Is.EqualTo (expected));
	}

	[Test]
	public void DoesNotScrollImageThatFits ()
	{
		double result = DocumentWorkspace.GetScrollValueWithinImage (0, 50, 0, viewLength: 300, pageSize: 400);
		Assert.That (result, Is.EqualTo (0));
	}
}
