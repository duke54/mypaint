using System.Collections.Immutable;
using System.Linq;

namespace Pinta.Core;

/// <summary>
/// The ways in which a tool can combine its drawing with the content of a layer.
/// These are all blend modes, and "overwrite", which replaces the content and is represented by null.
/// </summary>
public static class ToolBlending
{
	/// <summary>
	/// The available modes, in the order in which they are offered.
	/// The settings file contains the index, so new modes should be added at the end.
	/// </summary>
	public static ImmutableArray<BlendMode?> Modes { get; } = [
		BlendMode.Normal,
		null,
		.. UserBlendOps.GetAllBlendModeNames ()
			.Select (UserBlendOps.GetBlendModeByName)
			.Where (mode => mode != BlendMode.Normal)
			.Cast<BlendMode?> (),
	];

	public static string GetLabel (BlendMode? mode)
		=> mode switch {
			BlendMode.Normal => Translations.GetString ("Normal Blending"),
			null => Translations.GetString ("Overwrite"),
			BlendMode other => UserBlendOps.GetBlendModeName (other),
		};
}
