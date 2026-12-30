using Pinta.Core;

namespace Pinta.Effects;

// The names follow the usual names of the tilings in geometry and architecture.
public enum MosaicTileShape
{
	[Caption ("Square")] Square,
	[Caption ("Brick")] Brick,
	[Caption ("Ashlar")] Ashlar,
	[Caption ("Basketweave")] Basketweave,
	[Caption ("Herringbone")] Herringbone,
	[Caption ("Versailles")] Versailles,
	[Caption ("Triangle")] Triangle,
	[Caption ("Diamond")] Diamond,
	[Caption ("Hexagon")] Hexagon,
	[Caption ("Octagon & square")] OctagonSquare,
	[Caption ("Snub square")] SnubSquare,
	[Caption ("Pythagorean")] Pythagorean,
	[Caption ("Cairo")] Cairo,
	[Caption ("Tumbling blocks")] TumblingBlocks,
	[Caption ("Fish scale")] FishScale,
	[Caption ("Tetromino")] Tetromino,
	[Caption ("Pentomino")] Pentomino,
	[Caption ("Penrose")] Penrose,
	[Caption ("Mondrian")] Mondrian,
	[Caption ("Cobblestone")] Cobblestone,
	[Caption ("Amphitheater")] Amphitheater,
}
