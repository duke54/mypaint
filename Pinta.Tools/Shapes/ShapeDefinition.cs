using System;
using Pinta.Core;

namespace Pinta.Tools;

public enum ShapeCategory
{
	Basic,
	PolygonsAndStars,
	Arrows,
	Callouts,
	Symbols,
	Custom,
}

/// <summary>
/// A shape that can be chosen in the shapes tool.
/// </summary>
public sealed class ShapeDefinition
{
	private readonly Func<double, double, double, ShapePath> create_path;
	private readonly Lazy<double> aspect_ratio;

	/// <summary>
	/// Creates a shape whose outline is stretched to the size of the drawing.
	/// </summary>
	public ShapeDefinition (string id, string name, ShapeCategory category, ShapePath path)
	{
		Id = id;
		Name = name;
		Category = category;
		Path = path;
		create_path = (width, height, _) => path.FitTo (new RectangleD (0, 0, width, height));
		aspect_ratio = new (() => path.Bounds is { Width: > 0, Height: > 0 } b ? b.Width / b.Height : 1);
	}

	/// <summary>
	/// Creates a shape whose outline has rounded corners, which don't depend on the size of the drawing.
	/// </summary>
	/// <param name="createPath">Creates the outline for a width, a height, and a corner size.</param>
	public ShapeDefinition (string id, string name, ShapeCategory category, double aspectRatio, Func<double, double, double, ShapePath> createPath)
	{
		Id = id;
		Name = name;
		Category = category;
		UsesCornerSize = true;
		create_path = createPath;
		aspect_ratio = new (aspectRatio);
	}

	/// <summary>
	/// Identifies the shape in the settings file and in image files.
	/// </summary>
	public string Id { get; }

	/// <summary>
	/// The localized name.
	/// </summary>
	public string Name { get; }

	public ShapeCategory Category { get; }

	public bool UsesCornerSize { get; }

	/// <summary>
	/// The outline in any size, or null if it depends on the corner size.
	/// </summary>
	public ShapePath? Path { get; }

	/// <summary>
	/// The relation of the width to the height when the shape is not distorted.
	/// </summary>
	public double AspectRatio => aspect_ratio.Value;

	/// <returns>The outline between (0, 0) and (width, height).</returns>
	public ShapePath CreatePath (double width, double height, double cornerSize)
		=> create_path (width, height, cornerSize);
}
