using System;
using System.Collections.Immutable;

namespace Pinta.Core;

public enum SaveOptionKind
{
	/// <summary>
	/// A number between the minimum and the maximum of the option
	/// </summary>
	Number,

	/// <summary>
	/// The index of one of the choices of the option
	/// </summary>
	Choice,

	/// <summary>
	/// 0 (off) or 1 (on)
	/// </summary>
	Switch,
}

/// <summary>
/// A property of an image file that can be chosen when the image is saved.
/// </summary>
public sealed class SaveOption
{
	/// <summary>
	/// Part of the name in the settings file.
	/// </summary>
	public required string Id { get; init; }
	public required SaveOptionKind Kind { get; init; }
	public required string Label { get; init; }
	public string? Description { get; init; }
	public required int Default { get; init; }
	public int Minimum { get; init; }
	public int Maximum { get; init; } = 1;
	public ImmutableArray<string> Choices { get; init; } = [];

	/// <summary>
	/// Whether the option has an effect in combination with the values of the other options.
	/// </summary>
	public Func<SaveOptions, bool> IsRelevant { get; init; } = _ => true;

	/// <summary>
	/// Values can come from the settings file, so they aren't necessarily valid.
	/// </summary>
	internal bool IsValid (int value)
		=> Kind switch {
			SaveOptionKind.Choice => value >= 0 && value < Choices.Length,
			_ => value >= Minimum && value <= Maximum,
		};
}

/// <summary>
/// The chosen values for all options of a file format.
/// </summary>
public sealed class SaveOptions
{
	private readonly ImmutableDictionary<string, int> values;

	internal SaveOptions (string formatId, ImmutableDictionary<string, int> values)
	{
		FormatId = formatId;
		this.values = values;
	}

	public string FormatId { get; }

	/// <param name="id">The identifier of the option</param>
	public int this[string id]
		=> values[id];

	public bool IsOn (string id)
		=> values[id] != 0;

	public SaveOptions With (string id, int value)
		=> new (FormatId, values.SetItem (id, value));
}
