namespace Pinta.Tools;

internal static class SettingNames
{
	internal const string COLOR_PICKER_TOOL_SELECTION = "color-picker-tool-selection";
	internal const string COLOR_PICKER_SAMPLE_SIZE = "color-picker-sample-size";
	internal const string COLOR_PICKER_SAMPLE_TYPE = "color-picker-sample-type";

	internal const string PAINT_BRUSH_BRUSH = "paint-brush-brush";

	internal const string TEXT_FONT = "text-font";
	internal const string TEXT_BOLD = "text-bold";
	internal const string TEXT_ITALIC = "text-italic";
	internal const string TEXT_UNDERLINE = "text-underline";
	internal const string TEXT_STRIKETHROUGH = "text-strikethrough";
	internal const string TEXT_ALIGNMENT = "text-alignment";
	internal const string TEXT_STYLE = "text-style";
	internal const string TEXT_OUTLINE_WIDTH = "text-outline-width";

	internal const string RECOLOR_TOLERANCE = "recolor-tolerance";

	internal const string GRADIENT_TYPE = "gradient-type";
	internal const string GRADIENT_COLOR_MODE = "gradient-color-mode";
	internal const string GRADIENT_REPEAT_MODE = "gradient-repeat-mode";

	internal const string FREEFORM_SHAPE_FILL_TYPE = "freeform-shape-fill-type";
	internal const string FREEFORM_SHAPE_DASH_PATTERN = "freeform-shape-dash_pattern";

	internal const string LASSO_MODE = "lasso-mode";

	internal const string SHAPES_SHAPE = "shapes-shape";

	internal const string MOVE_PIXELS_SAMPLING = "move-pixels-sampling";

	internal static string SelectionConstraintMode (string prefix)
		=> $"{prefix}-constraint-mode";

	internal static string SelectionConstraintRatio (string prefix, string side)
		=> $"{prefix}-constraint-ratio-{side}";

	internal static string SelectionConstraintSize (string prefix, string side)
		=> $"{prefix}-constraint-size-{side}";

	internal static string Arrow1 (string prefix)
		=> $"{prefix}-arrow1";

	internal static string Arrow2 (string prefix)
		=> $"{prefix}-arrow2";

	internal static string ArrowSize (string prefix)
		=> $"{prefix}-arrow-size";

	internal static string ArrowAngle (string prefix)
		=> $"{prefix}-arrow-angle";

	internal static string ArrowLength (string prefix)
		=> $"{prefix}-arrow-length";

	internal static string FloodToolFillMode (FloodTool tool)
		=> FloodToolFillMode (tool.GetType ().Name.ToLowerInvariant ());

	internal static string FloodToolFillMode (string prefix)
		=> $"{prefix}-fill-mode";

	internal static string FloodToolFillTolerance (FloodTool tool)
		=> FloodToolFillTolerance (tool.GetType ().Name.ToLowerInvariant ());

	internal static string FloodToolFillTolerance (string prefix)
		=> $"{prefix}-fill-tolerance";

	internal static string FloodToolSampling (FloodTool tool)
		=> FloodToolSampling (tool.GetType ().Name.ToLowerInvariant ());

	internal static string FloodToolSampling (string prefix)
		=> $"{prefix}-sampling";

	internal static string BrushWidth (BaseBrushTool tool)
		=> BrushWidth (tool.GetType ().Name.ToLowerInvariant ());

	internal static string BrushWidth (string prefix)
		=> $"{prefix}-brush-width";

	internal static string BrushHardness (string prefix)
		=> $"{prefix}-brush-hardness";

	internal static string BrushSpacing (string prefix)
		=> $"{prefix}-brush-spacing";

	internal static string BrushStrength (string prefix)
		=> $"{prefix}-brush-strength";

	internal static string BrushMode (string prefix)
		=> $"{prefix}-brush-mode";

	internal static string ToneRange (string prefix)
		=> $"{prefix}-tone-range";

	internal static string PathSmoothing (string prefix)
		=> $"{prefix}-path-smoothing";

	internal static string PenPressure (string prefix)
		=> $"{prefix}-pen-pressure";

	internal static string FillPattern (string prefix)
		=> $"{prefix}-fill-pattern";

	internal static string FillStyle (string prefix)
		=> $"{prefix}-fill-style";

	internal static string ShapeType (string prefix)
		=> $"{prefix}-shape-type";

	internal static string DashPattern (string prefix)
		=> $"{prefix}-dash-pattern";

	internal static string Radius (string prefix)
		=> $"{prefix}-radius";
}
