namespace Pinta.Tools;

internal enum RetouchMode
{
	/// <summary>Moves the colors like a finger on wet paint</summary>
	Smudge,
	Blur,
	Sharpen,
	/// <summary>Makes the colors lighter</summary>
	Dodge,
	/// <summary>Makes the colors darker</summary>
	Burn,
}

/// <summary>
/// The brightness of the colors that are mainly changed by <see cref="RetouchMode.Dodge"/> and <see cref="RetouchMode.Burn"/>
/// </summary>
internal enum ToneRange
{
	All,
	Shadows,
	Midtones,
	Highlights,
}
