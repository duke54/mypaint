using System;
using NUnit.Framework;
using Pinta.Core;

namespace Pinta.Tools.Tests;

[TestFixture]
internal sealed class BoxDragTest
{
	private const double TOLERANCE = 1e-6;

	[OneTimeSetUp]
	public void Init ()
	{
		Cairo.Module.Initialize ();
	}

	private static readonly ShapeBox box = ShapeBox.FromRectangle (new RectangleD (10, 20, 40, 20));

	private static ShapeBox Drag (ShapeHandlePart part, PointD start, PointD end, bool constrain = false, bool isCentered = false, PointD? pivot = null)
		=> new BoxDrag (part, box, start, pivot ?? box.Center).MoveTo (end, constrain, isCentered);

	private static void AssertBox (ShapeBox actual, double left, double top, double width, double height, double angle = 0)
	{
		Assert.That (actual.Center.X, Is.EqualTo (left + width / 2).Within (TOLERANCE));
		Assert.That (actual.Center.Y, Is.EqualTo (top + height / 2).Within (TOLERANCE));
		Assert.That (actual.Width, Is.EqualTo (width).Within (TOLERANCE));
		Assert.That (actual.Height, Is.EqualTo (height).Within (TOLERANCE));
		Assert.That (actual.Angle, Is.EqualTo (angle).Within (TOLERANCE));
	}

	[Test]
	public void Move ()
	{
		// Whole pixels keep the image sharp.
		AssertBox (Drag (new (ShapeHandleAction.Move), new (15, 25), new (18.3, 21.6)), 13, 17, 40, 20);
	}

	[Test]
	public void Resize ()
	{
		ShapeHandlePart corner = new (ShapeHandleAction.Resize, 1, 1);
		AssertBox (Drag (corner, new (50, 40), new (70, 45)), 10, 20, 60, 25);
		AssertBox (Drag (corner, new (50, 40), new (70, 45), constrain: true), 10, 20, 60, 30);
		AssertBox (Drag (corner, new (50, 40), new (60, 45), isCentered: true), 0, 15, 60, 30);

		ShapeHandlePart left = new (ShapeHandleAction.Resize, -1, 0);
		AssertBox (Drag (left, new (10, 30), new (0, 90)), 0, 20, 50, 20);
	}

	[Test]
	public void Rotate ()
	{
		ShapeHandlePart rotation = new (ShapeHandleAction.Rotate);

		// A quarter turn around the center
		AssertBox (Drag (rotation, new (60, 30), new (30, 60)), 10, 20, 40, 20, Math.PI / 2);

		// Around the top left corner
		ShapeBox rotated = Drag (rotation, new (60, 20), new (10, 70), pivot: new (10, 20));
		Assert.That (rotated.Angle, Is.EqualTo (Math.PI / 2).Within (TOLERANCE));
		Assert.That (rotated.Center.X, Is.EqualTo (0).Within (TOLERANCE));
		Assert.That (rotated.Center.Y, Is.EqualTo (40).Within (TOLERANCE));

		// In steps of 15 degrees
		ShapeBox constrained = Drag (rotation, new (130, 30), new (130, 60), constrain: true);
		Assert.That (constrained.Angle, Is.EqualTo (Math.PI / 12).Within (TOLERANCE));
	}

	[Test]
	public void TransformMovesTheCorners ()
	{
		ShapeBox target = new (new (100, 80), -80, 30, 0.7);
		Cairo.Matrix matrix = box.GetTransform (target);

		foreach (int horizontal in new[] { -1, 1 }) {
			foreach (int vertical in new[] { -1, 1 }) {
				PointD start = box.GetHandlePosition (horizontal, vertical);
				PointD expected = target.GetHandlePosition (horizontal, vertical);
				double x = start.X, y = start.Y;
				matrix.TransformPoint (ref x, ref y);
				Assert.That (x, Is.EqualTo (expected.X).Within (TOLERANCE));
				Assert.That (y, Is.EqualTo (expected.Y).Within (TOLERANCE));
			}
		}
	}
}
