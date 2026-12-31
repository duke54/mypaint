using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

namespace Pinta.Core;

/// <summary>
/// Creates a prompt for Claude from a list of feature requests and bug reports.
/// The prompt is always English, like the source code.
/// </summary>
public static class ReportExport
{
	private const string PROMPT_FILE = "PROMPT.md";

	/// <param name="getImageReference">Returns the text for an image, depending on its file name.</param>
	public static string CreatePrompt (IReadOnlyList<Report> reports, Func<Report, string, string> getImageReference)
	{
		List<Report> bugs = [.. reports.Where (report => report.Kind == ReportKind.Bug)];
		List<Report> features = [.. reports.Where (report => report.Kind == ReportKind.Feature)];

		StringBuilder text = new ();
		text.AppendLine ($"# {PintaCore.ApplicationName}: {GetSummary (bugs.Count, features.Count)}");
		text.AppendLine ();
		text.AppendLine ($"The entries below were recorded in the image editor {PintaCore.ApplicationName}, which is based on Pinta (C#, GTK 4). Please work through all of them in the source code of the application:");
		text.AppendLine ();

		if (bugs.Count > 0)
			text.AppendLine ("- Bugs: repeat the steps, find the cause, and fix it. Where possible, add a test that fails without the fix. Look for the same mistake in similar places. If a bug can't be repeated, explain what was tried, and which information is missing.");

		if (features.Count > 0)
			text.AppendLine ("- New features: build each feature completely, including the menu item, the icon and the tests. If a description allows several readings, choose the most likely one and mention it.");

		text.AppendLine ("- Begin with the entries that are most important according to their severity or priority.");
		text.AppendLine ("- Finish with a list that shows the result for the ID of each entry.");

		if (bugs.Count > 0) {
			text.AppendLine ().AppendLine ("## Bugs");
			foreach (Report bug in bugs.OrderBy (bug => bug.Severity))
				AppendReport (text, bug, getImageReference);
		}

		if (features.Count > 0) {
			text.AppendLine ().AppendLine ("## New features");
			foreach (Report feature in features.OrderByDescending (feature => feature.Priority))
				AppendReport (text, feature, getImageReference);
		}

		return text.ToString ();
	}

	private static string GetSummary (int bugs, int features)
	{
		string bugText = bugs == 1 ? "1 bug" : $"{bugs} bugs";
		string featureText = features == 1 ? "1 new feature" : $"{features} new features";

		if (features == 0)
			return $"{bugText} to find and fix";

		return bugs == 0 ? $"{featureText} to add" : $"{bugText} to find and fix, {featureText} to add";
	}

	private static void AppendReport (StringBuilder text, Report report, Func<Report, string, string> getImageReference)
	{
		text.AppendLine ();
		text.AppendLine ($"### {report.Title.Trim ()}");
		text.AppendLine ();
		text.AppendLine ($"- ID: {report.Id}");
		text.AppendLine ($"- Recorded: {report.Created.ToString ("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} UTC");

		if (report.Kind == ReportKind.Bug) {
			AppendItem ("Tool or feature in use", report.Area);
			AppendItem ("Severity", report.Severity switch {
				BugSeverity.Crash => "crash or loss of work",
				BugSeverity.Unusable => "a function can't be used",
				BugSeverity.WrongResult => "wrong result",
				BugSeverity.Appearance => "wrong appearance",
				_ => throw new ArgumentOutOfRangeException (nameof (report)),
			});
			AppendItem ("Frequency", report.Frequency.ToString ().ToLowerInvariant ());
		} else {
			AppendItem ("Priority", report.Priority.ToString ().ToLowerInvariant ());
			AppendItem ("Location in the application", report.Location);
		}

		if (report.Kind == ReportKind.Bug) {
			AppendSection ("Context and description", report.Description);
			AppendSection ("Steps to repeat the bug", report.Steps);
			AppendSection ("Expected behavior", report.Expected);
			AppendCode ("Error messages", report.ErrorMessages);
		} else {
			AppendSection ("Description", report.Description);
			AppendSection ("Purpose", report.Purpose);
			AppendSection ("Similar features in other applications", report.Example);
		}

		if (report.Images.Count > 0)
			AppendSection ("Images", string.Join ("\n\n", report.Images.Select (image => getImageReference (report, image))));

		AppendCode ("Last actions", report.RecentActions);
		AppendCode ("System", report.SystemDescription);

		void AppendItem (string name, string value)
		{
			if (!string.IsNullOrWhiteSpace (value))
				text.AppendLine ($"- {name}: {value.Trim ().ReplaceLineEndings (" ")}");
		}

		void AppendSection (string title, string content)
		{
			if (!string.IsNullOrWhiteSpace (content))
				text.AppendLine ().AppendLine ($"#### {title}").AppendLine ().AppendLine (content.Trim ().ReplaceLineEndings ("\n"));
		}

		void AppendCode (string title, string content)
		{
			if (string.IsNullOrWhiteSpace (content))
				return;

			// The fence has to be longer than each one in the text.
			string fence = "```";
			while (content.Contains (fence))
				fence += "`";

			AppendSection (title, $"{fence}\n{content.Trim ()}\n{fence}");
		}
	}

	/// <summary>
	/// Creates a single file that contains the prompt together with all images.
	/// </summary>
	public static string CreateHtml (ReportStore store, IReadOnlyList<Report> reports)
	{
		// The markers can't be a part of the texts, because these are created for each file.
		string marker = Guid.NewGuid ().ToString ("N");
		string html = WebUtility.HtmlEncode (CreatePrompt (reports, (_, image) => $"[{image}]\n{marker}{image}{marker}"));

		foreach (string image in reports.SelectMany (report => report.Images)) {
			string data = Convert.ToBase64String (File.ReadAllBytes (store.GetImagePath (image)));
			html = html.Replace ($"{marker}{image}{marker}", $"<img alt=\"{image}\" src=\"data:image/png;base64,{data}\">");
		}

		return $$"""
			<!DOCTYPE html>
			<html lang="en">
			<head>
			<meta charset="utf-8">
			<title>{{PintaCore.ApplicationName}}: feature requests and bug reports</title>
			<style>
			body { margin: 2em auto; max-width: 60em; padding: 0 1em; font-family: sans-serif; line-height: 1.5; white-space: pre-wrap; overflow-wrap: break-word; }
			img { display: block; max-width: 100%; border: 1px solid gray; }
			</style>
			</head>
			<body>{{html}}</body>
			</html>

			""";
	}

	/// <summary>
	/// Creates the files for a folder or a repository: the prompt, and the images in a folder for each report.
	/// </summary>
	public static IEnumerable<ReportFile> CreateFiles (ReportStore store, IReadOnlyList<Report> reports)
	{
		foreach (Report report in reports)
			foreach (string image in report.Images)
				yield return new ReportFile (GetImageFile (report, image), File.ReadAllBytes (store.GetImagePath (image)));

		string prompt = CreatePrompt (reports, (report, image) => $"![{image}]({GetImageFile (report, image)})");
		yield return new ReportFile (PROMPT_FILE, Encoding.UTF8.GetBytes (prompt));

		static string GetImageFile (Report report, string image) => $"images/{report.Id}/{image}";
	}
}

/// <param name="Path">The relative path, always with slashes</param>
public sealed record ReportFile (string Path, byte[] Content);
