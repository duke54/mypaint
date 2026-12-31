using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Pinta.Core;

public enum ReportKind
{
	Feature,
	Bug,
}

public enum ReportPriority
{
	Low,
	Normal,
	High,
}

public enum BugSeverity
{
	/// <summary>The application ends, or work is lost.</summary>
	Crash,

	/// <summary>A function can't be used.</summary>
	Unusable,

	/// <summary>A function has a wrong result.</summary>
	WrongResult,

	/// <summary>Something looks wrong.</summary>
	Appearance,
}

public enum BugFrequency
{
	Unknown,
	Always,
	Sometimes,
	Once,
}

/// <summary>
/// A feature request or a bug report. See <see cref="ReportStore"/>.
/// </summary>
public sealed class Report
{
	/// <summary>
	/// The name of the report, which contains the time of its creation, so that the names of several computers differ.
	/// </summary>
	public required string Id { get; init; }

	public required ReportKind Kind { get; init; }

	/// <summary>
	/// The time of the creation (UTC)
	/// </summary>
	public required DateTime Created { get; init; }

	/// <summary>
	/// The time of the last change (UTC)
	/// </summary>
	public DateTime Changed { get; set; }

	/// <summary>
	/// The time when the report was sent (UTC), or null
	/// </summary>
	public DateTime? Sent { get; set; }

	/// <summary>
	/// Whether the report is still being written and is not a part of the list yet.
	/// </summary>
	public bool IsDraft { get; set; }

	/// <summary>
	/// Whether the feature was added or the bug was fixed. Such reports are not exported.
	/// </summary>
	public bool IsDone { get; set; }

	public string Title { get; set; } = string.Empty;
	public string Description { get; set; } = string.Empty;

	/// <summary>
	/// The file names of the images in the folder of the store
	/// </summary>
	public List<string> Images { get; init; } = [];

	#region Features

	/// <summary>
	/// What the feature makes possible
	/// </summary>
	public string Purpose { get; set; } = string.Empty;

	/// <summary>
	/// The menu, window or tool where the feature belongs
	/// </summary>
	public string Location { get; set; } = string.Empty;

	/// <summary>
	/// A similar feature of another application
	/// </summary>
	public string Example { get; set; } = string.Empty;

	public ReportPriority Priority { get; set; } = ReportPriority.Normal;

	#endregion

	#region Bugs

	/// <summary>
	/// The tool or feature in use when the bug occurred
	/// </summary>
	public string Area { get; set; } = string.Empty;

	public string Steps { get; set; } = string.Empty;
	public string Expected { get; set; } = string.Empty;
	public string ErrorMessages { get; set; } = string.Empty;
	public BugSeverity Severity { get; set; } = BugSeverity.WrongResult;
	public BugFrequency Frequency { get; set; } = BugFrequency.Unknown;

	/// <summary>
	/// The last actions before the report was started. See <see cref="ActivityLog"/>.
	/// </summary>
	public string RecentActions { get; set; } = string.Empty;

	#endregion

	/// <summary>
	/// The version of the application and the system, when the report was started
	/// </summary>
	public string SystemDescription { get; set; } = string.Empty;

	[JsonIgnore]
	public bool IsEmpty =>
		string.IsNullOrWhiteSpace (Title + Description + Purpose + Location + Example + Steps + Expected + ErrorMessages)
		&& Images.Count == 0;

	/// <summary>
	/// Whether the report contains enough to be useful.
	/// </summary>
	[JsonIgnore]
	public bool IsComplete => !string.IsNullOrWhiteSpace (Title) && !string.IsNullOrWhiteSpace (Description);

	public static Report Create (ReportKind kind, DateTime time)
		=> new () {
			Id = (kind == ReportKind.Bug ? "bug-" : "feature-") + time.ToString ("yyyyMMdd-HHmmss-ff", System.Globalization.CultureInfo.InvariantCulture),
			Kind = kind,
			Created = time,
			Changed = time,
			IsDraft = true,
		};
}
