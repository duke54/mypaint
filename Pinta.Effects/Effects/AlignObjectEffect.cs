using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

public sealed class AlignObjectEffect : BaseEffect
{
	public override string Icon => Resources.Icons.EffectsAlignObject;

	public override string Name => Translations.GetString ("Align Object");

	public override string EffectMenuCategory => Translations.GetString ("Object");

	public override bool IsConfigurable => true;

	public override bool IsTileable => false;

	public AlignObjectData Data => (AlignObjectData) EffectData!; // NRT - Set in constructor

	private readonly IChromeService chrome;

	public AlignObjectEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		EffectData = new AlignObjectData ();
	}
	public override async Task<bool> LaunchConfiguration ()
	{
		using AlignmentDialog dialog = new (chrome);

		// Align to the default position
		Data.Position = dialog.SelectedPosition;

		dialog.PositionChanged += (_, _) => {
			Data.Position = dialog.SelectedPosition;
		};

		Gtk.ResponseType response = await dialog.RunAsync ();

		dialog.Destroy ();

		return Gtk.ResponseType.Ok == response;
	}

	public override void Render (ImageSurface src, ImageSurface dest, ReadOnlySpan<RectangleI> rois)
	{
		// If no selection, it's the whole image
		RectangleI selection = rois[0];
		AlignPosition align = Data.Position;

		RectangleI objectBounds = Utility.GetObjectBounds (src, selection);

		// Calculate the new position for the object
		PointI newPosition = CalculateNewPosition (objectBounds, align, selection);

		// Draw the object in the new position
		MoveObject (src, dest, objectBounds, newPosition, selection);
	}

	private static PointI CalculateNewPosition (
		RectangleI objectBounds,
		AlignPosition align,
		RectangleI selectionBounds)
	{
		int x = align switch {
			AlignPosition.TopLeft or AlignPosition.CenterLeft or AlignPosition.BottomLeft or AlignPosition.Left
				=> selectionBounds.X,
			AlignPosition.TopCenter or AlignPosition.Center or AlignPosition.BottomCenter or AlignPosition.HorizontalCenter
				=> selectionBounds.X + selectionBounds.Width / 2 - objectBounds.Width / 2,
			AlignPosition.TopRight or AlignPosition.CenterRight or AlignPosition.BottomRight or AlignPosition.Right
				=> selectionBounds.X + selectionBounds.Width - objectBounds.Width,
			_ => objectBounds.X, // The object only moves vertically.
		};

		int y = align switch {
			AlignPosition.TopLeft or AlignPosition.TopCenter or AlignPosition.TopRight or AlignPosition.Top
				=> selectionBounds.Y,
			AlignPosition.CenterLeft or AlignPosition.Center or AlignPosition.CenterRight or AlignPosition.VerticalCenter
				=> selectionBounds.Y + selectionBounds.Height / 2 - objectBounds.Height / 2,
			AlignPosition.BottomLeft or AlignPosition.BottomCenter or AlignPosition.BottomRight or AlignPosition.Bottom
				=> selectionBounds.Y + selectionBounds.Height - objectBounds.Height,
			_ => objectBounds.Y, // The object only moves horizontally.
		};

		return new (x, y);
	}

	private static void MoveObject (
		ImageSurface src,
		ImageSurface dest,
		RectangleI objectBounds,
		PointI newPosition,
		RectangleI selectionBounds)
	{
		var src_data = src.GetReadOnlyPixelData ();
		var dst_data = dest.GetPixelData ();
		int width = src.Width;

		// Clear the selection area
		var backgroundColor = src.GetColorBgra (new PointI (selectionBounds.Left, selectionBounds.Top));
		for (int y = 0; y < selectionBounds.Height; y++) {
			var dst_row = dst_data.Slice ((selectionBounds.Y + y) * width + selectionBounds.X, selectionBounds.Width);
			dst_row.Fill (backgroundColor);
		}

		// Draw the object in the new position
		for (int y = 0; y < objectBounds.Height; y++) {
			var src_row = src_data.Slice ((objectBounds.Y + y) * width + objectBounds.X, objectBounds.Width);
			var dst_row = dst_data.Slice ((newPosition.Y + y) * width + newPosition.X, objectBounds.Width);
			src_row.CopyTo (dst_row);
		}
	}

	public sealed class AlignObjectData : EffectData
	{
		private AlignPosition position = AlignPosition.Center;

		[Caption ("Position")]
		public AlignPosition Position {
			get => position;
			set {
				if (value == position) return;
				position = value;
				FirePropertyChanged (nameof (Position));
			}
		}

		[Skip]
		public override bool IsDefault => Position == AlignPosition.Center;
	}
}

public enum AlignPosition
{
	TopLeft,
	TopCenter,
	TopRight,
	CenterLeft,
	Center,
	CenterRight,
	BottomLeft,
	BottomCenter,
	BottomRight,

	// The object keeps its vertical position.
	Left,
	HorizontalCenter,
	Right,

	// The object keeps its horizontal position.
	Top,
	VerticalCenter,
	Bottom,
}
