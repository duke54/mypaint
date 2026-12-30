using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Pinta.Core;

/// <summary>
/// An object for <see cref="NrbfWriter"/>.
/// </summary>
/// <param name="typeName">The name of the class with its namespace</param>
/// <param name="library">The assembly with the class, or null for system classes</param>
/// <param name="isValueType">Whether the object is a part of its parent</param>
internal sealed class NrbfObject (string typeName, string? library, bool isValueType = false)
{
	public string TypeName { get; } = typeName;
	public string? Library { get; } = library;
	public bool IsValueType { get; } = isValueType;

	/// <summary>
	/// The values can be numbers, strings, objects, and arrays.
	/// </summary>
	public List<(string Name, object Value)> Members { get; } = [];
}

/// <summary>
/// An array for <see cref="NrbfWriter"/>.
/// </summary>
/// <param name="elementTypeName">The name of a system class, or null if the array can contain any object</param>
internal sealed class NrbfArray (string? elementTypeName, IEnumerable<NrbfObject?> elements)
{
	public string? ElementTypeName { get; } = elementTypeName;
	public NrbfObject?[] Elements { get; } = [.. elements];
}

/// <summary>
/// Writes objects with the .NET Remoting Binary Format
/// (https://learn.microsoft.com/openspecs/windows_protocols/ms-nrbf/).
/// The order of the records and their identifiers are the same as in files that were created by .NET applications.
/// </summary>
internal sealed class NrbfWriter
{
	private enum RecordType : byte
	{
		Header = 0,
		ClassWithId = 1,
		SystemClassWithMembersAndTypes = 4,
		ClassWithMembersAndTypes = 5,
		String = 6,
		Array = 7,
		Reference = 9,
		Null = 10,
		MessageEnd = 11,
		Library = 12,
		MultipleNulls256 = 13,
		MultipleNulls = 14,
		ObjectArray = 16,
	}

	private enum MemberType : byte
	{
		Primitive = 0,
		String = 1,
		SystemClass = 3,
		Class = 4,
		ObjectArray = 5,
	}

	private readonly BinaryWriter writer;

	private readonly Dictionary<object, int> identifiers = new (ReferenceEqualityComparer.Instance);
	private readonly Dictionary<string, int> libraries = [];
	private readonly Dictionary<string, (int Id, string Signature)> classes = [];
	private readonly Queue<object> remaining_objects = [];

	private int next_id = 1;
	private object? previous_object;

	private NrbfWriter (BinaryWriter writer)
	{
		this.writer = writer;
	}

	/// <summary>
	/// Writes the object and all other objects that are referenced by it.
	/// </summary>
	public static void Write (Stream stream, NrbfObject root)
	{
		using BinaryWriter writer = new (stream, Encoding.UTF8, leaveOpen: true);
		new NrbfWriter (writer).Write (root);
	}

	private void Write (NrbfObject root)
	{
		WriteType (RecordType.Header);
		writer.Write (GetReference (root));
		writer.Write (-1);
		writer.Write (1); // Major version
		writer.Write (0); // Minor version

		while (remaining_objects.TryDequeue (out object? next)) {
			if (next is NrbfObject nextObject)
				WriteObject (nextObject, identifiers[next]);
			else
				WriteArray ((NrbfArray) next, identifiers[next]);
		}

		WriteType (RecordType.MessageEnd);
	}

	private void WriteType (RecordType type)
		=> writer.Write ((byte) type);

	/// <summary>
	/// Returns the identifier of an object, and ensures that the object will be written.
	/// </summary>
	private int GetReference (object value)
	{
		// The number is also incremented for known objects, like in .NET.
		if (!ReferenceEquals (value, previous_object))
			next_id++;

		previous_object = value;

		if (identifiers.TryGetValue (value, out int id))
			return id;

		id = next_id - 1;
		identifiers.Add (value, id);
		remaining_objects.Enqueue (value);
		return id;
	}

	private void WriteObject (NrbfObject value, int id)
	{
		string signature = string.Join ('\n', value.Members.Select (member => $"{member.Name}:{GetTypeName (member.Value)}"));

		if (classes.TryGetValue (value.TypeName, out var known) && known.Signature == signature) {

			WriteType (RecordType.ClassWithId);
			writer.Write (id);
			writer.Write (known.Id);

		} else {

			WriteLibraries (value);
			WriteType (value.Library is null ? RecordType.SystemClassWithMembersAndTypes : RecordType.ClassWithMembersAndTypes);
			writer.Write (id);
			writer.Write (value.TypeName);
			writer.Write (value.Members.Count);

			foreach (var (name, _) in value.Members)
				writer.Write (name);

			foreach (var (_, memberValue) in value.Members)
				writer.Write ((byte) GetMemberType (memberValue));

			foreach (var (_, memberValue) in value.Members)
				WriteTypeDetails (memberValue);

			if (value.Library is not null)
				writer.Write (libraries[value.Library]);

			classes.TryAdd (value.TypeName, (id, signature));
		}

		foreach (var (_, memberValue) in value.Members)
			WriteValue (memberValue);
	}

	/// <summary>
	/// The records with the names of the libraries precede the first class that uses them.
	/// </summary>
	private void WriteLibraries (NrbfObject value)
	{
		foreach (string? library in value.Members.Select (member => (member.Value as NrbfObject)?.Library).Prepend (value.Library)) {

			if (library is null || libraries.ContainsKey (library))
				continue;

			int id = next_id++;
			libraries.Add (library, id);
			WriteType (RecordType.Library);
			writer.Write (id);
			writer.Write (library);
		}
	}

	private static MemberType GetMemberType (object value)
		=> value switch {
			bool or byte or int or long => MemberType.Primitive,
			string => MemberType.String,
			NrbfObject { Library: null } => MemberType.SystemClass,
			NrbfObject => MemberType.Class,
			NrbfArray { ElementTypeName: null } => MemberType.ObjectArray,
			NrbfArray => MemberType.SystemClass,
			_ => throw new ArgumentException ($"The type {value.GetType ()} isn't supported."),
		};

	private static string GetTypeName (object value)
		=> value switch {
			NrbfObject nrbfObject => nrbfObject.TypeName,
			NrbfArray array => $"{array.ElementTypeName}[]",
			_ => value.GetType ().Name,
		};

	private void WriteTypeDetails (object value)
	{
		switch (value) {
			case bool:
				writer.Write ((byte) 1);
				break;
			case byte:
				writer.Write ((byte) 2);
				break;
			case int:
				writer.Write ((byte) 8);
				break;
			case long:
				writer.Write ((byte) 9);
				break;
			case NrbfObject nrbfObject:
				writer.Write (nrbfObject.TypeName);
				if (nrbfObject.Library is not null)
					writer.Write (libraries[nrbfObject.Library]);
				break;
			case NrbfArray { ElementTypeName: not null }:
				writer.Write (GetTypeName (value));
				break;
		}
	}

	private void WriteValue (object value)
	{
		switch (value) {
			case bool boolean:
				writer.Write (boolean);
				break;
			case byte number:
				writer.Write (number);
				break;
			case int number:
				writer.Write (number);
				break;
			case long number:
				writer.Write (number);
				break;
			case string text:
				WriteType (RecordType.String);
				writer.Write (next_id++);
				writer.Write (text);
				break;
			case NrbfObject { IsValueType: true } nrbfObject:
				WriteObject (nrbfObject, -next_id++);
				break;
			default:
				int reference = GetReference (value);
				WriteType (RecordType.Reference);
				writer.Write (reference);
				break;
		}
	}

	private void WriteArray (NrbfArray array, int id)
	{
		if (array.ElementTypeName is null) {
			WriteType (RecordType.ObjectArray);
			writer.Write (id);
			writer.Write (array.Elements.Length);
		} else {
			WriteType (RecordType.Array);
			writer.Write (id);
			writer.Write ((byte) 0); // The array has a single dimension.
			writer.Write (1);
			writer.Write (array.Elements.Length);
			writer.Write ((byte) MemberType.SystemClass);
			writer.Write (array.ElementTypeName);
		}

		int nulls = 0;

		foreach (NrbfObject? element in array.Elements) {

			if (element is null) {
				nulls++;
				continue;
			}

			WriteNulls (nulls);
			nulls = 0;
			WriteValue (element);
		}

		WriteNulls (nulls);
	}

	private void WriteNulls (int count)
	{
		switch (count) {
			case 0:
				break;
			case 1:
				WriteType (RecordType.Null);
				break;
			case <= 255:
				WriteType (RecordType.MultipleNulls256);
				writer.Write ((byte) count);
				break;
			default:
				WriteType (RecordType.MultipleNulls);
				writer.Write (count);
				break;
		}
	}
}
