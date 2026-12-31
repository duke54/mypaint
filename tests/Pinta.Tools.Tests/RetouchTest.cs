using System;
using System.Linq;
using Cairo;
using NUnit.Framework;
using Pinta.Core;

namespace Pinta.Tools.Tests;

[TestFixture]
internal sealed class RetouchTest
{
	private const int WIDTH = 150;
	private const int HEIGHT = 80;

	private static readonly ColorBgra red = ColorBgra.FromBgr (0, 0, 255);
	private static readonly ColorBgra blue = ColorBgra.FromBgr (255, 0, 0);

	[OneTimeSetUp]
	public void Initialize ()
	{
		Cairo.Module.Initialize ();
	}

	private static ImageSurface CreateImage (Func<int, int, ColorBgra> getColor)
	{
		ImageSurface surface = CairoExtensions.CreateImageSurface (Format.Argb32, WIDTH, HEIGHT);
		Span<ColorBgra> data = surface.GetPixelData ();
		for (int y = 0; y < HEIGHT; y++)
			for (int x = 0; x < WIDTH; x++)
				data[y * WIDTH + x] = getColor (x, y);
		surface.MarkDirty ();
		return surface;
	}

	private static ImageSurface CreateHalves () => CreateImage ((x, _) => x < WIDTH / 2 ? red : blue);

	private static ImageSurface CreateTexture ()
		=> CreateImage ((x, y) => ColorBgra.FromBgra ((byte) (x * 3), (byte) (y * 3), (byte) ((x ^ y) * 2), (byte) (255 - x)).ToPremultipliedAlpha ());

	private static ColorBgra Get (ImageSurface image, int x, int y) => image.GetColorBgra (new PointI (x, y));

	private static void AssertUnchangedOutside (ImageSurface original, ImageSurface result, RectangleI area)
	{
		for (int y = 0; y < HEIGHT; y++)
			for (int x = 0; x < WIDTH; x++)
				if (!area.Contains (x, y))
					Assert.That (Get (result, x, y), Is.EqualTo (Get (original, x, y)), $"{x}, {y}");
	}

	private static void AssertPremultiplied (ImageSurface image)
	{
		foreach (ColorBgra color in image.GetReadOnlyPixelData ())
			if (Math.Max (color.R, Math.Max (color.G, color.B)) > color.A)
				Assert.Fail (color.ToString ());
	}

	[Test]
	public void TiledArrayStoresValues ()
	{
		TiledArray<int> array = new (new Size (WIDTH, HEIGHT), (x, y, row) => {
			for (int i = 0; i < row.Length; i++)
				row[i] = y * WIDTH + x + i;
		});

		// Both areas contain borders of tiles.
		RectangleI written = new (50, 60, 90, 11);
		RectangleI all = new (0, 0, WIDTH, HEIGHT);
		TiledArray<int> copy = array.Clone ();
		array.Write (written, [.. Enumerable.Range (0, written.Width * written.Height).Select (i => -i)]);

		int[] values = new int[WIDTH * HEIGHT];
		int[] copiedValues = new int[WIDTH * HEIGHT];
		array.Read (all, values);
		copy.Read (all, copiedValues);

		for (int i = 0; i < values.Length; i++) {
			int x = i % WIDTH;
			int y = i / WIDTH;
			int expected = written.Contains (x, y) ? -((y - written.Y) * written.Width + x - written.X) : i;
			Assert.That (values[i], Is.EqualTo (expected));
			Assert.That (copiedValues[i], Is.EqualTo (i));
		}

		// The original stays the same if the copy is changed.
		copy = array.Clone ();
		copy.Write (all, new int[WIDTH * HEIGHT]);
		int[] after = new int[WIDTH * HEIGHT];
		array.Read (all, after);
		Assert.That (after, Is.EqualTo (values));
	}

	[Test]
	public void DabsHaveEqualDistances ()
	{
		DabPath path = new (new (0, 0), 3);
		PointD[] points = [.. path.MoveTo (new (2, 0)), .. path.MoveTo (new (7, 0)), .. path.MoveTo (new (10, 0))];
		Assert.That (points.Select (point => Math.Round (point.X, 6)), Is.EqualTo (new[] { 3, 6, 9 }));
	}

	[Test]
	public void SmudgeMovesColors ()
	{
		using ImageSurface original = CreateHalves ();
		using ImageSurface result = original.Clone ();

		SmudgeStroke stroke = new (original, new (60, 40), 20, 0.75, 0.5);
		RectangleI changed = stroke.MoveTo (new (100, 40), result);

		// Red was moved into the blue half, and gets weaker with the distance.
		Assert.That (Get (result, 80, 40).R, Is.GreaterThan (180));
		Assert.That (Get (result, 90, 40).R, Is.InRange (10, Get (result, 80, 40).R - 1));
		Assert.That (Get (result, 80, 55), Is.EqualTo (blue));
		AssertUnchangedOutside (original, result, changed);
	}

	[Test]
	public void SmudgeKeepsUniformColor ()
	{
		using ImageSurface original = CreateImage ((_, _) => ColorBgra.FromBgra (10, 60, 90, 130));
		using ImageSurface result = original.Clone ();
		new SmudgeStroke (original, new (-5, 40), 30, 0, 0.8).MoveTo (new (WIDTH + 20, 90), result);
		Assert.That (result.GetReadOnlyPixelData ().SequenceEqual (original.GetReadOnlyPixelData ()));
	}

	[Test]
	public void FiltersKeepValidColors ([Values] RetouchMode mode, [Values] ToneRange range)
	{
		using ImageSurface original = CreateTexture ();
		using ImageSurface result = new RetouchFilter (mode, 1, range).Render (original, original.GetBounds ());
		AssertPremultiplied (result);
	}

	[Test]
	public void BlurAndSharpen ()
	{
		using ImageSurface original = CreateImage ((x, _) => x < WIDTH / 2 ? ColorBgra.FromBgr (80, 80, 80) : ColorBgra.FromBgr (160, 160, 160));
		RectangleI area = new (WIDTH / 2 - 20, 10, 40, 30);

		using ImageSurface blurred = new RetouchFilter (RetouchMode.Blur, 0.5).Render (original, area);
		Assert.That (Get (blurred, 19, 5).R, Is.InRange (100, 119));
		Assert.That (Get (blurred, 20, 5).R, Is.InRange (121, 140));
		Assert.That (Get (blurred, 0, 5).R, Is.EqualTo (80));

		using ImageSurface sharpened = new RetouchFilter (RetouchMode.Sharpen, 0.5).Render (original, area);
		Assert.That (Get (sharpened, 19, 5).R, Is.LessThan (70));
		Assert.That (Get (sharpened, 20, 5).R, Is.GreaterThan (170));
		Assert.That (Get (sharpened, 0, 5).R, Is.EqualTo (80));
	}

	[Test]
	public void DodgeAndBurn ()
	{
		byte GetResult (RetouchMode mode, ToneRange range, byte value)
		{
			using ImageSurface original = CreateImage ((_, _) => ColorBgra.FromBgr (value, value, value));
			using ImageSurface result = new RetouchFilter (mode, 0.5, range).Render (original, new (10, 10, 1, 1));
			return Get (result, 0, 0).R;
		}

		Assert.That (GetResult (RetouchMode.Dodge, ToneRange.All, 128), Is.GreaterThan (150));
		Assert.That (GetResult (RetouchMode.Burn, ToneRange.All, 128), Is.LessThan (100));
		Assert.That (GetResult (RetouchMode.Dodge, ToneRange.All, 0), Is.EqualTo (0));
		Assert.That (GetResult (RetouchMode.Burn, ToneRange.All, 255), Is.EqualTo (255));

		// The range determines which colors are changed more.
		Assert.That (GetResult (RetouchMode.Burn, ToneRange.Shadows, 200), Is.GreaterThan (GetResult (RetouchMode.Burn, ToneRange.Highlights, 200)));
		Assert.That (GetResult (RetouchMode.Burn, ToneRange.Shadows, 40), Is.LessThan (GetResult (RetouchMode.Burn, ToneRange.Highlights, 40)));
	}

	[Test]
	public void LiquifyPushFollowsMouse ()
	{
		using ImageSurface original = CreateHalves ();
		using ImageSurface result = original.Clone ();
		LiquifyState state = new (new UserLayer (original), original);

		RectangleI changed = state.Push (new (WIDTH / 2, 40), new (WIDTH / 2 + 12, 40), 30, 1);
		state.Render (result, changed);

		// The border between the colors has moved almost as far as the mouse pointer.
		int border = Enumerable.Range (0, WIDTH).First (x => Get (result, x, 40).B > 128);
		Assert.That (border, Is.InRange (WIDTH / 2 + 8, WIDTH / 2 + 12));
		Assert.That (Enumerable.Range (0, WIDTH).First (x => Get (result, x, 75).B > 128), Is.EqualTo (WIDTH / 2));
		AssertUnchangedOutside (original, result, changed);
	}

	[TestCase (LiquifyMode.Grow, 1)]
	[TestCase (LiquifyMode.Shrink, -1)]
	public void LiquifyChangesSize (LiquifyMode mode, int expectedSign)
	{
		using ImageSurface original = CreateImage ((x, y) => Math.Abs (x - 75) < 10 && Math.Abs (y - 40) < 10 ? red : blue);
		using ImageSurface result = original.Clone ();
		LiquifyState state = new (new UserLayer (original), original);

		for (int i = 0; i < 10; i++)
			state.Apply (mode, new (75.5, 40.5), 35, 1);
		state.Render (result, original.GetBounds ());

		int before = original.GetReadOnlyPixelData ().ToArray ().Count (color => color.R > 128);
		int after = result.GetReadOnlyPixelData ().ToArray ().Count (color => color.R > 128);
		Assert.That (Math.Sign (after - before), Is.EqualTo (expectedSign));
		Assert.That (Math.Abs (after - before), Is.GreaterThan (before / 4));
	}

	[Test]
	public void LiquifyTwist ()
	{
		// The upper half is red. If it is turned clockwise, the red part moves to the right side.
		using ImageSurface original = CreateImage ((_, y) => y < 40 ? red : blue);
		using ImageSurface result = original.Clone ();
		LiquifyState state = new (new UserLayer (original), original);

		for (int i = 0; i < 12; i++)
			state.Apply (LiquifyMode.TwistClockwise, new (75, 40), 30, 1);
		state.Render (result, original.GetBounds ());

		Assert.That (Get (result, 80, 41), Is.EqualTo (red));
		Assert.That (Get (result, 69, 38), Is.EqualTo (blue));
	}

	[Test]
	public void LiquifyCanBeRestored ()
	{
		using ImageSurface original = CreateTexture ();
		using ImageSurface result = original.Clone ();
		LiquifyState state = new (new UserLayer (original), original);

		state.Push (new (-10, 20), new (60, 50), 20, 1);
		LiquifyState copy = state.Clone ();
		for (int i = 0; i < 5; i++)
			copy.Apply (LiquifyMode.TwistCounterclockwise, new (70, 40), 30, 1);
		copy.Render (result, original.GetBounds ());
		AssertPremultiplied (result);
		Assert.That (!result.GetReadOnlyPixelData ().SequenceEqual (original.GetReadOnlyPixelData ()));

		for (int i = 0; i < 200; i++)
			copy.Apply (LiquifyMode.Restore, new (60, 40), 300, 1);
		copy.Render (result, original.GetBounds ());
		Assert.That (result.GetReadOnlyPixelData ().SequenceEqual (original.GetReadOnlyPixelData ()));

		// The state before the last stroke was not changed.
		state.Render (result, original.GetBounds ());
		Assert.That (!result.GetReadOnlyPixelData ().SequenceEqual (original.GetReadOnlyPixelData ()));
	}
}
