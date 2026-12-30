using System.Linq;
using NUnit.Framework;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class RecentFileTest
{
	private static RecentFileManager CreateManager (params string[] uris)
	{
		RecentFileManager manager = new ();

		foreach (string uri in uris)
			manager.AddUri (uri);

		return manager;
	}

	[OneTimeSetUp]
	public void Init ()
	{
		Gio.Module.Initialize ();
	}

	[Test]
	public void MostRecentFileComesFirst ()
	{
		RecentFileManager manager = CreateManager ("file:///a", "file:///b", "file:///a");

		Assert.That (manager.FileUris, Is.EqualTo (new[] { "file:///a", "file:///b" }));
	}

	[Test]
	public void OldestFilesAreRemoved ()
	{
		RecentFileManager manager = CreateManager ([.. Enumerable.Range (0, 15).Select (i => $"file:///{i}")]);

		Assert.That (manager.FileUris, Has.Count.EqualTo (RecentFileManager.MaximumFileCount));
		Assert.That (manager.FileUris[0], Is.EqualTo ("file:///14"));
		Assert.That (manager.FileUris[^1], Is.EqualTo ("file:///5"));
	}

	[Test]
	public void RoundTrip ()
	{
		RecentFileManager manager = CreateManager ("file:///a%20b", "file:///c");
		RecentFileManager restored = new ();

		restored.LoadFiles (manager.SerializeFiles ());

		Assert.That (restored.FileUris, Is.EqualTo (manager.FileUris));
	}

	[Test]
	public void EmptyListIsRestored ()
	{
		RecentFileManager manager = CreateManager ("file:///a");

		manager.LoadFiles ("");

		Assert.That (manager.FileUris, Is.Empty);
	}
}
