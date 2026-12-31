using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class ReportTest
{
	private string directory = string.Empty;

	[SetUp]
	public void CreateDirectory ()
		=> directory = Directory.CreateTempSubdirectory ("reports").FullName;

	[TearDown]
	public void DeleteDirectory ()
		=> Directory.Delete (directory, recursive: true);

	private static readonly byte[] png = [0x89, (byte) 'P', (byte) 'N', (byte) 'G', 1, 2, 3];

	private static Report AddReport (ReportStore store, ReportKind kind, string title)
	{
		Report report = store.GetDraft (kind);
		report.Title = title;
		report.Description = "Description of " + title;
		report.IsDraft = false;
		store.Save ();
		return report;
	}

	[Test]
	public void ListIsTheSameAfterLoading ()
	{
		ReportStore store = new (directory);
		Report bug = AddReport (store, ReportKind.Bug, "Text \"disappears\"");
		bug.Area = "Tools > Text";
		bug.Severity = BugSeverity.Crash;
		string image = store.AddImage (bug, png);
		store.GetDraft (ReportKind.Feature).Title = "Not finished";
		store.Save ();

		ReportStore loaded = new (directory);

		Assert.That (loaded.Reports, Has.Count.EqualTo (2));
		Assert.That (loaded.Reports[0].Title, Is.EqualTo (bug.Title));
		Assert.That (loaded.Reports[0].Area, Is.EqualTo (bug.Area));
		Assert.That (loaded.Reports[0].Severity, Is.EqualTo (BugSeverity.Crash));
		Assert.That (loaded.Reports[0].Images, Is.EqualTo (new[] { image }));
		Assert.That (File.ReadAllBytes (loaded.GetImagePath (image)), Is.EqualTo (png));
		Assert.That (loaded.GetDraft (ReportKind.Feature).Title, Is.EqualTo ("Not finished"));
		Assert.That (loaded.GetOpenReports (ReportKind.Feature), Is.Empty);
	}

	[Test]
	public void ImagesAreRemovedWithTheirReport ()
	{
		ReportStore store = new (directory);
		Report bug = AddReport (store, ReportKind.Bug, "A");
		string first = store.AddImage (bug, png);
		string second = store.AddImage (bug, png);
		Assert.That (second, Is.Not.EqualTo (first));

		store.Remove (bug);

		Assert.That (File.Exists (store.GetImagePath (first)), Is.False);
		Assert.That (File.Exists (store.GetImagePath (second)), Is.False);
		Assert.That (new ReportStore (directory).Reports, Is.Empty);
	}

	[Test]
	public void DamagedListIsKept ()
	{
		File.WriteAllText (Path.Combine (directory, "reports.json"), "[{");
		Assert.That (new ReportStore (directory).Reports, Is.Empty);
		Assert.That (Directory.GetFiles (directory).Select (path => File.ReadAllText (path)), Is.EqualTo (new[] { "[{" }));
	}

	[Test]
	public void PromptContainsAllFields ()
	{
		Report bug = Report.Create (ReportKind.Bug, new DateTime (2026, 12, 31, 9, 30, 0, DateTimeKind.Utc));
		bug.Title = "Crash";
		bug.Description = "The window closes.";
		bug.Area = "Tools > Text";
		bug.Steps = "Press Ctrl+Z";
		bug.Expected = "Nothing";
		bug.ErrorMessages = "at ```a```";
		bug.RecentActions = "09:29 Tool: Text";
		bug.SystemDescription = "SteamOS";
		bug.Images.Add ("a.png");

		Report feature = Report.Create (ReportKind.Feature, new DateTime (2026, 12, 31, 9, 30, 0, DateTimeKind.Utc));
		feature.Title = "Stars";
		feature.Description = "Draws stars.";
		feature.Purpose = "Decoration";
		feature.Location = "Effects > Render";
		feature.Example = "Another application";

		string prompt = ReportExport.CreatePrompt ([bug, feature], (_, image) => $"<{image}>");

		foreach (string text in (string[]) [
			"1 bug to find and fix, 1 new feature to add", "### Crash", bug.Id, "2026-12-31 09:30 UTC", bug.Description, bug.Area,
			bug.Steps, bug.Expected, bug.RecentActions, bug.SystemDescription, "<a.png>",
			"### Stars", feature.Id, feature.Description, feature.Purpose, feature.Location, feature.Example])
			Assert.That (prompt, Does.Contain (text));

		// The fence of the error message is longer than the one inside of it.
		Assert.That (prompt, Does.Contain ("````\nat ```a```\n````"));
	}

	[Test]
	public void WebPageContainsImagesAndNoMarkupFromTexts ()
	{
		ReportStore store = new (directory);
		Report bug = AddReport (store, ReportKind.Bug, "<script>");
		store.AddImage (bug, png);

		string html = ReportExport.CreateHtml (store, [bug]);

		Assert.That (html, Does.Not.Contain ("<script>"));
		Assert.That (html, Does.Contain ("&lt;script&gt;"));
		Assert.That (html, Does.Contain ($"src=\"data:image/png;base64,{Convert.ToBase64String (png)}\""));
	}

	#region Sending

	/// <summary>
	/// Behaves like the interface of GitHub for the contents of a repository.
	/// </summary>
	private sealed class FakeRepository : HttpMessageHandler
	{
		public Dictionary<string, byte[]> Files { get; } = [];
		public HttpStatusCode? Error { get; init; }

		protected override async Task<HttpResponseMessage> SendAsync (HttpRequestMessage request, CancellationToken cancellationToken)
		{
			const string START = "https://api.github.com/repos/owner/name/contents/";
			string url = request.RequestUri!.AbsoluteUri;

			Assert.That (url, Does.StartWith (START));
			Assert.That (request.Headers.Authorization!.ToString (), Is.EqualTo ("Bearer key"));
			Assert.That (request.Headers.UserAgent, Is.Not.Empty);

			if (Error is HttpStatusCode error)
				return new HttpResponseMessage (error);

			string path = Uri.UnescapeDataString (url[START.Length..]);
			byte[]? current = Files.GetValueOrDefault (path);

			if (request.Method == HttpMethod.Get)
				return current is null
					? new HttpResponseMessage (HttpStatusCode.NotFound)
					: new HttpResponseMessage (HttpStatusCode.OK) { Content = new StringContent ($$"""{"sha": "{{ReportUploader.GetHash (current)}}"}""") };

			Assert.That (request.Content!.Headers.ContentLength, Is.GreaterThan (0));
			using JsonDocument content = JsonDocument.Parse (await request.Content.ReadAsStringAsync (cancellationToken));

			// GitHub refuses changes without the hash of the previous file.
			string? previous = content.RootElement.TryGetProperty ("sha", out JsonElement sha) ? sha.GetString () : null;
			Assert.That (previous, Is.EqualTo (current is null ? null : ReportUploader.GetHash (current)));

			Files[path] = content.RootElement.GetProperty ("content").GetBytesFromBase64 ();
			return new HttpResponseMessage (HttpStatusCode.Created);
		}
	}

	[Test]
	public async Task OnlyChangedFilesAreSent ()
	{
		FakeRepository repository = new ();
		using HttpClient client = new (repository);
		ReportUploader uploader = new (client, "owner/name", "key");
		ReportFile image = new ("images/a b/1.png", png);

		Assert.That (await uploader.SendAsync ([image, new ("PROMPT.md", Encoding.UTF8.GetBytes ("first"))], "message"), Is.EqualTo (2));
		Assert.That (await uploader.SendAsync ([image, new ("PROMPT.md", Encoding.UTF8.GetBytes ("second"))], "message"), Is.EqualTo (1));

		Assert.That (repository.Files["images/a b/1.png"], Is.EqualTo (png));
		Assert.That (Encoding.UTF8.GetString (repository.Files["PROMPT.md"]), Is.EqualTo ("second"));
	}

	[TestCase (HttpStatusCode.Unauthorized)]
	[TestCase (HttpStatusCode.Forbidden)]
	[TestCase (HttpStatusCode.NotFound)]
	[TestCase (HttpStatusCode.InternalServerError)]
	public void ErrorsAreExplained (HttpStatusCode error)
	{
		using HttpClient client = new (new FakeRepository { Error = error });
		ReportUploader uploader = new (client, "owner/name", "key");
		ReportUploadException exception = Assert.ThrowsAsync<ReportUploadException> (() => uploader.SendAsync ([new ("a", png)], "message"))!;
		Assert.That (exception.Message, Is.Not.Empty);
	}

	[Test]
	public void HashIsTheSameAsInGit ()
		=> Assert.That (ReportUploader.GetHash (Encoding.UTF8.GetBytes ("hello\n")), Is.EqualTo ("ce013625030ba8dba906f756967f9e9ca394464a"));

	[TestCase ("owner/name", ExpectedResult = true)]
	[TestCase ("owner", ExpectedResult = false)]
	[TestCase ("https://github.com/owner/name", ExpectedResult = false)]
	[TestCase ("owner/name?x", ExpectedResult = false)]
	public bool RepositoryNamesAreChecked (string text)
		=> ReportUploader.IsRepositoryName (text);

	#endregion
}
