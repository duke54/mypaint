using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// A white square with four arrows for moving the origin of a fill or a selection.
/// </summary>
internal sealed class OriginHandle : IToolHandle
{
	private const float HALF_SIZE = 8.5f;
	private const float GRAB_DISTANCE = 11;
	private const float ARROW_LENGTH = 6;
	private const float ARROW_HEAD = 2.5f;

	private static readonly Gdk.RGBA fill_color = new () { Red = 1, Green = 1, Blue = 1, Alpha = 0.9f };
	private static readonly Gdk.RGBA line_color = new () { Red = 0, Green = 0, Blue = 0, Alpha = 0.9f };

	private readonly IWorkspaceService workspace;

	public OriginHandle (IWorkspaceService workspace)
	{
		this.workspace = workspace;
	}

	public bool Active { get; set; }

	/// <summary>
	/// The pixel on which the handle is shown.
	/// </summary>
	public PointI Position { get; set; }

	private PointD WindowPosition
		=> workspace.CanvasPointToView (new PointD (Position.X + 0.5, Position.Y + 0.5));

	public bool ContainsPoint (PointD canvasPoint)
	{
		if (!Active)
			return false;

		PointD distance = workspace.CanvasPointToView (canvasPoint) - WindowPosition;
		return distance.X is >= -GRAB_DISTANCE and <= GRAB_DISTANCE && distance.Y is >= -GRAB_DISTANCE and <= GRAB_DISTANCE;
	}

	/// <summary>
	/// The area of the window in which the handle is drawn.
	/// </summary>
	public RectangleI GetInvalidateRect ()
	{
		PointD position = WindowPosition;
		const double MARGIN = HALF_SIZE + 2;
		return new RectangleD (position.X - MARGIN, position.Y - MARGIN, 2 * MARGIN, 2 * MARGIN).ToInt ();
	}

	public void Draw (Gtk.Snapshot snapshot)
	{
		// The lines are sharp if they are in the center of a pixel.
		float x = (float) System.Math.Floor (WindowPosition.X) + 0.5f;
		float y = (float) System.Math.Floor (WindowPosition.Y) + 0.5f;

		Graphene.Rect bounds = Graphene.Rect.Alloc ();
		bounds.Init (x - HALF_SIZE + 0.5f, y - HALF_SIZE + 0.5f, 2 * HALF_SIZE - 1, 2 * HALF_SIZE - 1);

		Gsk.PathBuilder square = Gsk.PathBuilder.New ();
		square.AddRect (bounds);
		Gsk.Path squarePath = square.ToPath ();

		snapshot.AppendFill (squarePath, Gsk.FillRule.Winding, fill_color);
		snapshot.AppendStroke (squarePath, Gsk.Stroke.New (1), line_color);

		Gsk.PathBuilder arrows = Gsk.PathBuilder.New ();

		foreach (var (dx, dy) in new[] { (1f, 0f), (-1f, 0f), (0f, 1f), (0f, -1f) }) {

			float endX = x + dx * ARROW_LENGTH;
			float endY = y + dy * ARROW_LENGTH;

			arrows.MoveTo (x, y);
			arrows.LineTo (endX, endY);
			arrows.MoveTo (endX - dx * ARROW_HEAD - dy * ARROW_HEAD, endY - dy * ARROW_HEAD - dx * ARROW_HEAD);
			arrows.LineTo (endX, endY);
			arrows.LineTo (endX - dx * ARROW_HEAD + dy * ARROW_HEAD, endY - dy * ARROW_HEAD + dx * ARROW_HEAD);
		}

		snapshot.AppendStroke (arrows.ToPath (), Gsk.Stroke.New (1), line_color);
	}
}
