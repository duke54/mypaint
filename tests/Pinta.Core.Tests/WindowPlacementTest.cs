using NUnit.Framework;
using Pinta.Docking;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class WindowPlacementTest
{
	private static readonly Size workspace = new (1000, 600);
	private static readonly Size minimum_size = new (150, 120);

	[TestCase (10, 20, false, false, 10, 20)]
	[TestCase (740, 30, true, false, 60, 30)]
	[TestCase (740, 390, true, true, 60, 10)]
	[TestCase (400, 200, false, false, 400, 200)] // In the center
	public void PositionIsMeasuredFromNearestCorner (int x, int y, bool isRight, bool isBottom, int offsetX, int offsetY)
	{
		RectangleI bounds = new (x, y, 200, 200);
		WindowPlacement placement = WindowPlacement.FromBounds (bounds, workspace, hasFixedSize: false);

		Assert.That (placement, Is.EqualTo (new WindowPlacement (isRight, isBottom, offsetX, offsetY, bounds.Size)));
		Assert.That (placement.GetPosition (bounds.Size, workspace), Is.EqualTo (bounds.Location));
	}

	[Test]
	public void WindowStaysAtRightSide ()
	{
		RectangleI bounds = new (795, 5, 200, 200);
		WindowPlacement placement = WindowPlacement.FromBounds (bounds, workspace, hasFixedSize: false);

		Assert.That (placement.GetPosition (bounds.Size, new Size (1500, 900)), Is.EqualTo (new PointI (1295, 5)));
	}

	[Test]
	public void LargeWindowIsReduced ()
	{
		RectangleI result = WindowPlacement.Constrain (new RectangleI (-20, 100, 1200, 900), minimum_size, workspace);

		Assert.That (result, Is.EqualTo (new RectangleI (0, 0, 1000, 600)));
	}

	[Test]
	public void WindowIsMovedIntoWorkspace ()
	{
		RectangleI result = WindowPlacement.Constrain (new RectangleI (950, 590, 200, 200), minimum_size, workspace);

		Assert.That (result, Is.EqualTo (new RectangleI (800, 400, 200, 200)));
	}

	[Test]
	public void TitleStaysVisibleInSmallWorkspace ()
	{
		RectangleI result = WindowPlacement.Constrain (new RectangleI (30, 40, 200, 200), minimum_size, new Size (100, 80));

		Assert.That (result, Is.EqualTo (new RectangleI (0, 0, 150, 120)));
	}

	[TestCase (6, 300, 0, 300)] // Left side
	[TestCase (793, 393, 800, 400)] // Lower right corner
	[TestCase (305, 95, 300, 100)] // Next to the other window, with the same upper edge
	[TestCase (320, 120, 320, 120)] // Too far away
	[TestCase (305, 500, 305, 500)] // Only windows at the same height are relevant for the horizontal position
	public void MovedWindowSnaps (int x, int y, int expectedX, int expectedY)
	{
		RectangleI[] otherWindows = [new RectangleI (100, 100, 200, 150)];
		Size size = y == 500 ? new Size (200, 50) : new Size (200, 200);

		PointI result = WindowPlacement.Snap (new RectangleI (new PointI (x, y), size), otherWindows, workspace, distance: 8);

		Assert.That (result, Is.EqualTo (new PointI (expectedX, expectedY)));
	}

	[Test]
	public void SettingsText ()
	{
		WindowPlacement placement = new (IsRight: true, IsBottom: false, 5, 12, new Size (230, 400));

		Assert.That (placement.Serialize (), Is.EqualTo ("right top 5 12 230 400"));
		Assert.That (WindowPlacement.Parse (placement.Serialize ()), Is.EqualTo (placement));
	}

	[TestCase ("")]
	[TestCase ("right top 5 12 230")]
	[TestCase ("right middle 5 12 230 400")]
	[TestCase ("left top 5 x 230 400")]
	[TestCase ("left top 5 12 -230 400")]
	public void InvalidSettingsTextIsIgnored (string text)
	{
		Assert.That (WindowPlacement.Parse (text), Is.Null);
	}
}
