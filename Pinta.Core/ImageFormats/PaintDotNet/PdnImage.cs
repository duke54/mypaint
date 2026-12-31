using System;
using System.Collections.Generic;
using System.Collections.Immutable;

namespace Pinta.Core;

/// <summary>
/// The content of a .pdn file.
/// </summary>
/// <param name="Layers">The first layer is the lowest layer.</param>
/// <param name="Metadata">Additional information, for example the resolution</param>
internal sealed record PdnImage (
	Size Size,
	ImmutableArray<PdnLayer> Layers,
	ImmutableArray<KeyValuePair<string, string>> Metadata);

/// <param name="Pixels">Colors with straight alpha</param>
internal sealed record PdnLayer (
	string Name,
	bool IsVisible,
	bool IsBackground,
	byte Opacity,
	BlendMode BlendMode,
	ColorBgra[] Pixels)
{
	/// <summary>
	/// Additional information, for example the properties of a text
	/// </summary>
	public ImmutableArray<KeyValuePair<string, string>> Metadata { get; init; } = [];
}

/// <summary>
/// The names in the serialized part of a .pdn file.
/// </summary>
/// <remarks>
/// The structure of the files is known from the MIT-licensed project pypdn
/// (https://github.com/addisonElliott/pypdn) and from its example files.
/// </remarks>
internal static class PdnNames
{
	public const string DOCUMENT = "PaintDotNet.Document";
	public const string LAYER_LIST = "PaintDotNet.LayerList";
	public const string BITMAP_LAYER = "PaintDotNet.BitmapLayer";
	public const string BITMAP_LAYER_PROPERTIES = "PaintDotNet.BitmapLayer+BitmapLayerProperties";
	public const string LAYER_PROPERTIES = "PaintDotNet.Layer+LayerProperties";
	public const string LAYER_BLEND_MODE = "PaintDotNet.LayerBlendMode";
	public const string SURFACE = "PaintDotNet.Surface";
	public const string MEMORY_BLOCK = "PaintDotNet.MemoryBlock";

	private const string BLEND_OPERATION_PREFIX = "PaintDotNet.UserBlendOps+";

	/// <summary>
	/// The position in this list is the number of the blend mode in the file.
	/// </summary>
	private static readonly (BlendMode BlendMode, string ClassName)[] blend_modes = [
		(BlendMode.Normal, "NormalBlendOp"),
		(BlendMode.Multiply, "MultiplyBlendOp"),
		(BlendMode.Additive, "AdditiveBlendOp"),
		(BlendMode.ColorBurn, "ColorBurnBlendOp"),
		(BlendMode.ColorDodge, "ColorDodgeBlendOp"),
		(BlendMode.Reflect, "ReflectBlendOp"),
		(BlendMode.Glow, "GlowBlendOp"),
		(BlendMode.Overlay, "OverlayBlendOp"),
		(BlendMode.Difference, "DifferenceBlendOp"),
		(BlendMode.Negation, "NegationBlendOp"),
		(BlendMode.Lighten, "LightenBlendOp"),
		(BlendMode.Darken, "DarkenBlendOp"),
		(BlendMode.Screen, "ScreenBlendOp"),
		(BlendMode.Xor, "XorBlendOp"),
	];

	public static bool Contains (BlendMode blendMode)
		=> GetNumber (blendMode) >= 0;

	/// <returns>A negative number if paint.net doesn't have the blend mode.</returns>
	public static int GetNumber (BlendMode blendMode)
		=> Array.FindIndex (blend_modes, entry => entry.BlendMode == blendMode);

	public static string GetClassName (BlendMode blendMode)
		=> BLEND_OPERATION_PREFIX + blend_modes[GetNumber (blendMode)].ClassName;

	public static BlendMode? GetBlendMode (int number)
		=> number >= 0 && number < blend_modes.Length ? blend_modes[number].BlendMode : null;

	public static BlendMode? GetBlendMode (string className)
	{
		int number = Array.FindIndex (blend_modes, entry => BLEND_OPERATION_PREFIX + entry.ClassName == className);
		return GetBlendMode (number);
	}
}
