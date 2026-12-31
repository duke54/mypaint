using System.Data;

namespace Pinta.Core;

internal static class SettingNames
{
	internal const string DEFAULT_IMAGE_TYPE = "default-image-type";

	internal const string SELECTION_COMBINE_MODE = "selection-combine-mode";
	internal const string SELECTION_QUALITY = "selection-quality";
	internal const string SELECTION_FLIP_SCOPE = "selection-flip-scope";

	internal const string SHOW_CANVAS_GRID = "show-canvas-grid";
	internal const string CANVAS_GRID_WIDTH = "canvas-grid-width";
	internal const string CANVAS_GRID_HEIGHT = "canvas-grid-height";

	internal const string SHOW_CANVAS_AXONOMETRIC_GRID = "show-canvas-axonometric-grid";
	internal const string CANVAS_AXONOMETRIC_WIDTH = "canvas-axonometric-grid-width";

	internal const string ENABLE_ANIMATIONS = "ui-animations";
	internal const string TRANSLUCENT_WINDOWS = "ui-translucent-windows";
	internal const string OVERSCROLL = "ui-overscroll";
	internal const string AUTO_SCROLL = "ui-auto-scroll";
	internal const string AUTO_SELECT_VISIBLE_LAYER = "ui-auto-select-visible-layer";
	internal const string COLOR_SCHEME = "color-scheme";
	internal const string LANGUAGE = "ui-language";
	internal const string CANVAS_SHADOW = "canvas-shadow";
	internal const string CANVAS_CUSTOM_BORDER = "canvas-custom-border";
	internal const string CANVAS_BORDER_COLOR = "canvas-border-color";
	internal const string CHECKERBOARD_BRIGHTNESS = "canvas-checkerboard-brightness";

	internal const string SEPARATE_OBJECT_LAYERS = "tools-separate-object-layers";

	internal const string PRIMARY_COLOR = "primary-color";
	internal const string SECONDARY_COLOR = "secondary-color";
	internal const string RECENT_COLORS = "recently-used-colors";

	internal static string SaveOption (string formatId, string optionId)
	{
		return $"save-{formatId}-{optionId}";
	}

	internal static string ToolAntialias (BaseTool tool)
	{
		return $"{tool.GetType ().Name.ToLowerInvariant ()}-antialias";
	}

	internal static string ToolFillPattern (BaseTool tool)
	{
		return $"{tool.GetType ().Name.ToLowerInvariant ()}-fill-pattern";
	}

	internal static string ToolAlphaBlend (BaseTool tool)
	{
		return $"{tool.GetType ().Name.ToLowerInvariant ()}-alpha-blend";
	}
}
