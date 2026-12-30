using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// Contains the shapes that belong to the application, and the custom shapes of the user.
/// </summary>
public sealed class ShapeCatalog
{
	public const string FILE_EXTENSION = ".xaml";

	private const string CUSTOM_ID_PREFIX = "custom/";

	private readonly string custom_directory;

	/// <param name="customDirectory">The directory with the files of the user, which doesn't have to exist.</param>
	public ShapeCatalog (string customDirectory)
	{
		custom_directory = customDirectory;
		Reload ();
	}

	public ImmutableArray<ShapeDefinition> Shapes { get; private set; }

	/// <summary>
	/// Gets the shape with the given ID, or the default shape if it is not available any more.
	/// </summary>
	public ShapeDefinition Find (string id)
		=> Shapes.FirstOrDefault (shape => shape.Id == id) ?? Shapes.First (shape => shape.Id == BuiltInShapes.DEFAULT_ID);

	/// <summary>
	/// Reads the files with custom shapes again.
	/// </summary>
	public void Reload ()
	{
		Shapes = [.. BuiltInShapes.All, .. LoadCustomShapes ()];
	}

	/// <summary>
	/// Copies a file to the directory with the custom shapes, if it contains a valid shape.
	/// A file with the same name is replaced.
	/// </summary>
	/// <exception cref="FormatException">The file does not contain a shape that can be used.</exception>
	public ShapeDefinition Import (Stream stream, string fileName)
	{
		using MemoryStream content = new ();
		stream.CopyTo (content);

		string name = Path.GetFileNameWithoutExtension (fileName);
		string id = CUSTOM_ID_PREFIX + name;

		content.Position = 0;
		ShapeFileReader.Read (content, id, name);

		Directory.CreateDirectory (custom_directory);
		File.WriteAllBytes (Path.Combine (custom_directory, name + FILE_EXTENSION), content.ToArray ());

		Reload ();

		return Find (id);
	}

	private List<ShapeDefinition> LoadCustomShapes ()
	{
		List<ShapeDefinition> result = [];

		if (!Directory.Exists (custom_directory))
			return result;

		foreach (string file in Directory.EnumerateFiles (custom_directory)) {

			if (!Path.GetExtension (file).Equals (FILE_EXTENSION, StringComparison.OrdinalIgnoreCase))
				continue;

			string name = Path.GetFileNameWithoutExtension (file);

			try {
				using FileStream stream = File.OpenRead (file);
				result.Add (ShapeFileReader.Read (stream, CUSTOM_ID_PREFIX + name, name));
			} catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException) {
				// One invalid file must not prevent the use of the others.
				Console.Error.WriteLine ($"The shape file {file} could not be loaded: {e.Message}");
			}
		}

		result.Sort ((a, b) => string.Compare (a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));

		return result;
	}
}
