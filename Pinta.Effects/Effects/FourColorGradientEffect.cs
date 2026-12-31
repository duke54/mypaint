using System;
using System.Numerics;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Fills the area with a gradient that has a different color in each corner.
/// </summary>
public sealed class FourColorGradientEffect (IServiceProvider services) : OptionsEffect<FourColorGradientEffect.FourColorGradientData> (services)
{
	private readonly ILivePreview live_preview = services.GetService<ILivePreview> ();

	public override string Icon => Resources.Icons.EffectsRenderFourColorGradient;

	public override string Name => Translations.GetString ("Four-Color Gradient");

	public override string EffectMenuCategory => Translations.GetString ("Render");

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		RectangleI bounds = live_preview.RenderBounds;
		Vector4 topLeft = ToVector (Data.TopLeft);
		Vector4 topRight = ToVector (Data.TopRight);
		Vector4 bottomLeft = ToVector (Data.BottomLeft);
		Vector4 bottomRight = ToVector (Data.BottomRight);
		bool isSmooth = Data.Smooth;

		PixelRows.Render (source, destination, area, 1, (y, sourceRow, destinationRow) => {

			float vertical = GetPosition (y - bounds.Top, bounds.Height);
			Vector4 left = Vector4.Lerp (topLeft, bottomLeft, vertical);
			Vector4 right = Vector4.Lerp (topRight, bottomRight, vertical);

			for (int i = 0; i < sourceRow.Length; i++) {
				Vector4 mixed = Vector4.Lerp (left, right, GetPosition (area.Left + i - bounds.Left, bounds.Width));
				ColorBgra color = ColorBgra.FromBgraClamped (mixed.X + 0.5f, mixed.Y + 0.5f, mixed.Z + 0.5f, mixed.W + 0.5f);
				destinationRow[i] = Data.KeepImage ? color.DrawnOn (sourceRow[i]) : color;
			}
		});

		float GetPosition (int pixel, int size)
		{
			float position = size > 1 ? pixel / (float) (size - 1) : 0;
			return isSmooth ? position * position * (3 - 2 * position) : position;
		}

		static Vector4 ToVector (Color color)
		{
			ColorBgra premultiplied = color.ToColorBgra ();
			return new (premultiplied.B, premultiplied.G, premultiplied.R, premultiplied.A);
		}
	}

	public sealed class FourColorGradientData : EffectData
	{
		[Caption ("Top Left")]
		public Color TopLeft { get; set; } = new (0.95, 0.35, 0.3);

		[Caption ("Top Right")]
		public Color TopRight { get; set; } = new (0.98, 0.8, 0.25);

		[Caption ("Bottom Left")]
		public Color BottomLeft { get; set; } = new (0.35, 0.3, 0.8);

		[Caption ("Bottom Right")]
		public Color BottomRight { get; set; } = new (0.2, 0.75, 0.6);

		[Caption ("Smooth Transition at the Corners")]
		public bool Smooth { get; set; } = false;

		[Caption ("Draw on the Image")]
		public bool KeepImage { get; set; } = true;
	}
}
