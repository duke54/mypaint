using System.Linq;
using NUnit.Framework;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class StoredPixelsTest
{
	[OneTimeSetUp]
	public void Init ()
	{
		GLib.Module.Initialize ();
	}

	private static ColorBgra[] CreatePixels (int count)
		=> [.. Enumerable.Range (0, count).Select (i => ColorBgra.FromUInt32 ((uint) i * 2654435761u))];

	[Test]
	public void PixelsAreTheSameAfterTheyWereInAFile ()
	{
		StoredPixels stored = new (CreatePixels (StoredPixels.MinimumFileLength + 7));

		stored.MoveToFile ();
		Assert.That (stored.IsInMemory, Is.False);

		Assert.That (stored.Load (), Is.EqualTo (CreatePixels (StoredPixels.MinimumFileLength + 7)));
		Assert.That (stored.IsInMemory, Is.True);
	}

	[Test]
	public void ChangedPixelsAreStoredAgain ()
	{
		StoredPixels stored = new (CreatePixels (StoredPixels.MinimumFileLength));
		stored.MoveToFile ();
		stored.Load ()[5] = ColorBgra.Red;
		stored.MoveToFile ();
		Assert.That (stored.Load ()[5], Is.EqualTo (ColorBgra.Red));
	}

	[Test]
	public void SmallAmountsStayInMemory ()
	{
		StoredPixels stored = new (CreatePixels (100));
		stored.MoveToFile ();
		Assert.That (stored.IsInMemory, Is.True);
	}
}
