using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pinta.Core;

/// <summary>
/// The list of all feature requests and bug reports, together with their images.
/// </summary>
public sealed class ReportStore
{
	private const string LIST_FILE = "reports.json";
	private const string IMAGE_DIRECTORY = "images";

	private static readonly JsonSerializerOptions json_options = new () {
		WriteIndented = true,
		Converters = { new JsonStringEnumConverter () },
	};

	private readonly string directory;
	private readonly List<Report> reports;

	/// <param name="directory">The folder with the list. It doesn't need to exist.</param>
	public ReportStore (string directory)
	{
		this.directory = directory;
		reports = Load ();
	}

	/// <summary>
	/// All reports, from the oldest to the newest one
	/// </summary>
	public IReadOnlyList<Report> Reports => reports;

	/// <summary>
	/// The reports that are part of the prompt
	/// </summary>
	public IEnumerable<Report> GetOpenReports (ReportKind kind)
		=> reports.Where (report => report.Kind == kind && !report.IsDraft && !report.IsDone);

	/// <summary>
	/// Returns the report that is still being written, or a new one.
	/// </summary>
	public Report GetDraft (ReportKind kind)
	{
		if (reports.Find (report => report.Kind == kind && report.IsDraft) is Report draft)
			return draft;

		Report result = Report.Create (kind, DateTime.UtcNow);
		reports.Add (result);
		return result;
	}

	public void Remove (Report report)
	{
		foreach (string image in report.Images.ToArray ())
			RemoveImage (report, image);

		reports.Remove (report);
		Save ();
	}

	public string GetImagePath (string image)
		=> Path.Combine (directory, IMAGE_DIRECTORY, image);

	/// <param name="png">The content of a PNG file</param>
	/// <returns>The name of the new image</returns>
	public string AddImage (Report report, ReadOnlySpan<byte> png)
	{
		int number = 1;
		string name;

		do
			name = $"{report.Id}-{number++}.png";
		while (File.Exists (GetImagePath (name)));

		Directory.CreateDirectory (Path.Combine (directory, IMAGE_DIRECTORY));

		using (FileStream file = File.Create (GetImagePath (name)))
			file.Write (png);

		report.Images.Add (name);
		Save ();
		return name;
	}

	public void RemoveImage (Report report, string image)
	{
		report.Images.Remove (image);
		File.Delete (GetImagePath (image));
	}

	public void Save ()
	{
		Directory.CreateDirectory (directory);

		// The previous list stays complete if the application or the computer stops in the meantime.
		string path = Path.Combine (directory, LIST_FILE);
		File.WriteAllBytes (path + ".tmp", JsonSerializer.SerializeToUtf8Bytes (reports, json_options));
		File.Move (path + ".tmp", path, overwrite: true);
	}

	private List<Report> Load ()
	{
		string path = Path.Combine (directory, LIST_FILE);

		if (!File.Exists (path))
			return [];

		try {
			return JsonSerializer.Deserialize<List<Report>> (File.ReadAllBytes (path), json_options) ?? [];
		} catch (JsonException e) {
			// The file is kept, because its content might be repaired by hand.
			Console.Error.WriteLine ($"The list of reports can't be read: {e.Message}");
			File.Move (path, path + ".damaged", overwrite: true);
			return [];
		}
	}
}
