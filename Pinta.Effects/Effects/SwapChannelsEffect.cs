using System;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Uses the values of a color channel for another channel.
/// </summary>
public sealed class SwapChannelsEffect (IServiceProvider services) : OptionsEffect<SwapChannelsEffect.SwapChannelsData> (services)
{
	public override string Icon => Resources.Icons.EffectsColorSwapChannels;

	public override string Name => Translations.GetString ("Swap Channels");

	public override string EffectMenuCategory => Translations.GetString ("Color");

	protected override ColorBgra Render (in ColorBgra color)
	{
		ColorBgra straight = color.ToStraightAlpha ();

		return ColorBgra.FromBgra (
			GetValue (straight, Data.Blue),
			GetValue (straight, Data.Green),
			GetValue (straight, Data.Red),
			GetValue (straight, Data.Alpha)).ToPremultipliedAlpha ();
	}

	private static byte GetValue (ColorBgra color, ChannelSource source)
		=> source switch {
			ChannelSource.Red => color.R,
			ChannelSource.Green => color.G,
			ChannelSource.Blue => color.B,
			ChannelSource.Alpha => color.A,
			ChannelSource.Brightness => color.GetIntensityByte (),
			ChannelSource.InvertedRed => (byte) (255 - color.R),
			ChannelSource.InvertedGreen => (byte) (255 - color.G),
			ChannelSource.InvertedBlue => (byte) (255 - color.B),
			ChannelSource.InvertedAlpha => (byte) (255 - color.A),
			ChannelSource.InvertedBrightness => (byte) (255 - color.GetIntensityByte ()),
			ChannelSource.Zero => 0,
			_ => 255,
		};

	public enum ChannelSource
	{
		Red,
		Green,
		Blue,

		[Caption ("Transparency (Alpha)")]
		Alpha,

		Brightness,

		[Caption ("Inverted Red")]
		InvertedRed,

		[Caption ("Inverted Green")]
		InvertedGreen,

		[Caption ("Inverted Blue")]
		InvertedBlue,

		[Caption ("Inverted Transparency (Alpha)")]
		InvertedAlpha,

		[Caption ("Inverted Brightness")]
		InvertedBrightness,

		[Caption ("0 (Minimum)")]
		Zero,

		[Caption ("255 (Maximum)")]
		Maximum,
	}

	public sealed class SwapChannelsData : EffectData
	{
		[Caption ("New Value of Red")]
		public ChannelSource Red { get; set; } = ChannelSource.Blue;

		[Caption ("New Value of Green")]
		public ChannelSource Green { get; set; } = ChannelSource.Green;

		[Caption ("New Value of Blue")]
		public ChannelSource Blue { get; set; } = ChannelSource.Red;

		[Caption ("New Value of the Transparency (Alpha)")]
		public ChannelSource Alpha { get; set; } = ChannelSource.Alpha;
	}
}
