using System.Text.Json;

namespace Pinta.Core;

/// <summary>
/// Describes the text or the shape that a layer shows, so that it can be edited again later.
/// </summary>
/// <param name="Kind">Identifies the format of the data.</param>
/// <param name="Data">The properties of the text or the shape. Only the tool that has created it can read them.</param>
/// <param name="X">The left end of the visible pixels, when the data was written.</param>
/// <param name="Y">The top end of the visible pixels, when the data was written.</param>
/// <param name="Fingerprint">Identifies the visible pixels. See <see cref="PixelFingerprint"/>.</param>
public sealed record LayerContent (string Kind, string Data, int X, int Y, string Fingerprint)
{
	/// <summary>
	/// Creates the text for image files.
	/// </summary>
	public string Serialize ()
		=> JsonSerializer.Serialize (this);

	/// <returns>The content, or null if the text is not valid.</returns>
	public static LayerContent? Parse (string? text)
	{
		if (string.IsNullOrEmpty (text))
			return null;

		try {
			return
				JsonSerializer.Deserialize<LayerContent> (text) is LayerContent { Kind: not null, Data: not null, Fingerprint: not null } result
				? result
				: null;
		} catch (JsonException) {
			return null;
		}
	}
}

/// <summary>
/// A content that belongs to the current pixels of a layer.
/// </summary>
/// <param name="VisibleArea">The area of the layer that contains all visible pixels.</param>
public readonly record struct LayerContentMatch (LayerContent Content, RectangleI VisibleArea)
{
	/// <summary>
	/// How far the pixels have been moved since the data was written.
	/// </summary>
	public PointI Offset => new (VisibleArea.X - Content.X, VisibleArea.Y - Content.Y);
}
