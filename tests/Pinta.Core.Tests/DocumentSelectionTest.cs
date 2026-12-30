using System;
using System.Linq;
using Cairo;
using NUnit.Framework;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class DocumentSelectionTest
{
	private const int SIZE = 40;

	[OneTimeSetUp]
	public void Init ()
	{
		Module.Initialize ();
	}

	[TearDown]
	public void TearDown ()
	{
		DocumentSelection.UseAntialiasing = true;
	}

	/// <returns>How much of each pixel is selected.</returns>
	private static byte[] GetCoverage (DocumentSelection selection)
	{
		using ImageSurface surface = CairoExtensions.CreateImageSurface (Format.Argb32, SIZE, SIZE);

		using (Context g = new (surface)) {
			selection.Clip (g);
			g.SetSourceColor (new Color (0, 0, 0));
			g.Paint ();
		}

		surface.Flush ();

		return [.. surface.GetReadOnlyPixelData ().ToArray ().Select (p => p.A)];
	}

	[Test]
	public void EllipseIsSmooth ()
	{
		DocumentSelection selection = new ();
		selection.CreateEllipseSelection (new RectangleD (5, 10, 30, 20));

		byte[] coverage = GetCoverage (selection);

		Assert.That (coverage.Sum (c => c) / 255.0, Is.EqualTo (Math.PI * 15 * 10).Within (0.6));
		Assert.That (coverage.Count (c => c is > 0 and < 255), Is.GreaterThan (40));

		// The ellipse is symmetrical.
		for (int y = 0; y < SIZE; y++)
			for (int x = 0; x < SIZE; x++)
				Assert.That (coverage[y * SIZE + x], Is.EqualTo (coverage[(SIZE - 1 - y) * SIZE + SIZE - 1 - x]).Within (3));

		Assert.That (selection.GetPixelBounds (), Is.EqualTo (new RectangleI (5, 10, 30, 20)));
	}

	[Test]
	public void PixelatedSelectionHasNoPartialPixels ()
	{
		DocumentSelection.UseAntialiasing = false;

		DocumentSelection selection = new ();
		selection.CreateEllipseSelection (new RectangleD (5, 10, 30, 20));

		byte[] coverage = GetCoverage (selection);

		Assert.That (coverage, Has.All.AnyOf (0, 255));
		Assert.That (coverage.Count (c => c == 255), Is.EqualTo (Math.PI * 15 * 10).Within (12));
	}

	[Test]
	public void ClipDoesNotChangeTheAntialiasingOfTheContext ()
	{
		using ImageSurface surface = CairoExtensions.CreateImageSurface (Format.Argb32, SIZE, SIZE);
		using Context g = new (surface);
		g.Antialias = Antialias.None;

		DocumentSelection selection = new ();
		selection.CreateRectangleSelection (new RectangleD (0, 0, 5, 5));
		selection.Clip (g);

		Assert.That (g.Antialias, Is.EqualTo (Antialias.None));
	}

	[Test]
	public void TransformKeepsFractions ()
	{
		DocumentSelection selection = new ();
		selection.CreateRectangleSelection (new RectangleD (10, 10, 20, 10));

		// Rotation around the center of the rectangle.
		Matrix rotation = CairoExtensions.CreateIdentityMatrix ();
		rotation.Translate (20, 15);
		rotation.Rotate (0.3);
		rotation.Translate (-20, -15);

		DocumentSelection rotated = selection.Transform (rotation);
		RectangleD bounds = rotated.GetBounds ();

		Assert.That (bounds.Width, Is.EqualTo (20 * Math.Cos (0.3) + 10 * Math.Sin (0.3)).Within (0.01));
		Assert.That (bounds.Height, Is.EqualTo (10 * Math.Cos (0.3) + 20 * Math.Sin (0.3)).Within (0.01));
		Assert.That (GetCoverage (rotated).Sum (c => c) / 255.0, Is.EqualTo (200).Within (0.6));

		RectangleI pixels = rotated.GetPixelBounds ();
		Assert.That (pixels.X, Is.EqualTo ((int) Math.Floor (bounds.X)));
		Assert.That (pixels.X + pixels.Width, Is.EqualTo ((int) Math.Ceiling (bounds.X + bounds.Width)));
	}

	[Test]
	public void OffsetUsesPixels ()
	{
		DocumentSelection selection = new ();
		selection.CreateRectangleSelection (new RectangleD (10, 10, 20, 10));

		selection.Offset (3);
		Assert.That (selection.GetPixelBounds (), Is.EqualTo (new RectangleI (7, 7, 26, 16)));

		selection.Offset (-5);
		Assert.That (selection.GetPixelBounds (), Is.EqualTo (new RectangleI (12, 12, 16, 6)));
	}

	[Test]
	public void InvertAndLimitUsePixels ()
	{
		DocumentSelection selection = new ();
		selection.CreateRectangleSelection (new RectangleD (0, 0, SIZE, 10));

		selection.Invert (new Size (SIZE, SIZE));
		Assert.That (selection.GetPixelBounds (), Is.EqualTo (new RectangleI (0, 10, SIZE, SIZE - 10)));

		Assert.That (selection.LimitToImage (new Size (20, 25)), Is.True);
		Assert.That (selection.GetPixelBounds (), Is.EqualTo (new RectangleI (0, 10, 20, 15)));
	}
}
