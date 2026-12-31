using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Pinta.Core;

namespace Pinta.Tools;

public enum ToolOptionSection
{
	BrushAndFill,
	ShapeAndStyle,
	Selection,
	Text,
	Gradient,
	FloodAndRecolor,
	ColorPicker,
	Sampling,
	Options,
}

public enum ToolOptionKind
{
	/// <summary>One of several named values. The setting holds a number.</summary>
	Choice,
	/// <summary>A number within a range.</summary>
	Number,
	/// <summary>On or off.</summary>
	Switch,
	/// <summary>A Pango font description.</summary>
	Font,
	/// <summary>A dash pattern, such as "- -".</summary>
	DashPattern,
}

/// <summary>
/// An item of the tools' toolbars that has a default value, which can be
/// chosen in the Settings window.
/// </summary>
public sealed class ToolOption
{
	/// <summary>
	/// Identifies the option in the settings file.
	/// </summary>
	public required string Id { get; init; }
	public required ToolOptionSection Section { get; init; }
	public required ToolOptionKind Kind { get; init; }
	public required string Label { get; init; }

	/// <summary>
	/// The value that is used until the user chooses a different default.
	/// </summary>
	public required object FactoryDefault { get; init; }

	/// <summary>
	/// The names of the tools' settings which are initialized from this option.
	/// </summary>
	public required ImmutableArray<string> SettingKeys { get; init; }

	/// <summary>
	/// The names and values that are available for <see cref="ToolOptionKind.Choice"/>.
	/// </summary>
	public ImmutableArray<(string Label, int Value)> Choices { get; init; } = [];

	public int Minimum { get; init; } = 0;
	public int Maximum { get; init; } = 100;

	internal string DefaultKey => $"default/{Id}";
}

/// <summary>
/// Manages the default tool and the default values for the items in the tools' toolbars.
///
/// The tools read their options from the settings when the toolbar is created. When the application
/// starts, the default values are copied to these settings, so that each session begins with them.
/// </summary>
public static class ToolDefaults
{
	public const string FactoryDefaultTool = nameof (PaintBrushTool);

	private const string DEFAULT_TOOL = "default/tool";

	private static readonly ImmutableArray<string> brush_tools = [
		Prefix<PaintBrushTool> (),
		Prefix<EraserTool> (),
		Prefix<FreeformShapeTool> (),
		Prefix<CloneStampTool> (),
		Prefix<RecolorTool> (),
	];

	/// <summary>
	/// The tools that use a brush tip with a hardness and a spacing.
	/// </summary>
	private static readonly ImmutableArray<string> brush_tip_tools = [
		Prefix<PaintBrushTool> (),
		Prefix<EraserTool> (),
		Prefix<CloneStampTool> (),
		Prefix<RecolorTool> (),
	];

	private static readonly ImmutableArray<string> shape_tools = [
		Prefix<ShapesTool> (),
		Prefix<RectangleTool> (),
		Prefix<LineCurveTool> (),
		Prefix<RoundedRectangleTool> (),
		Prefix<EllipseTool> (),
	];

	private static readonly ImmutableArray<string> flood_tools = [
		Prefix<MagicWandTool> (),
		Prefix<PaintBucketTool> (),
	];

	/// <summary>
	/// The selection tools that can have a fixed ratio or a fixed size.
	/// </summary>
	private static readonly ImmutableArray<string> constrained_selection_tools = [
		Prefix<RectangleSelectTool> (),
		Prefix<EllipseSelectTool> (),
	];

	private static readonly Lazy<ImmutableArray<ToolOption>> options = new (CreateOptions);

	/// <summary>
	/// All options that are independent of add-ins.
	/// </summary>
	public static ImmutableArray<ToolOption> Options => options.Value;

	/// <summary>
	/// Creates the option for the type of the paint brush. The available brushes
	/// are only known after the add-ins have been loaded.
	/// </summary>
	public static ToolOption CreateBrushTypeOption (IEnumerable<BasePaintBrush> brushes)
		=> CreateBrushTypeOption (brushes.Select ((brush, index) => (brush.Name, index)).ToImmutableArray ());

	private static ToolOption CreateBrushTypeOption (ImmutableArray<(string, int)> choices) => new () {
		Id = "brush-type",
		Section = ToolOptionSection.BrushAndFill,
		Kind = ToolOptionKind.Choice,
		Label = Translations.GetString ("Brush type"),
		FactoryDefault = 0,
		SettingKeys = [SettingNames.PAINT_BRUSH_BRUSH],
		Choices = choices,
	};

	private static ImmutableArray<ToolOption> AllOptions
		=> Options.Add (CreateBrushTypeOption (ImmutableArray<(string, int)>.Empty));

	/// <summary>
	/// Gets the name of the type of the tool that is active when the application starts.
	/// </summary>
	public static string GetDefaultTool (ISettingsService settings)
		=> settings.GetSetting (DEFAULT_TOOL, FactoryDefaultTool);

	public static void SetDefaultTool (ISettingsService settings, string toolTypeName)
		=> settings.PutSetting (DEFAULT_TOOL, toolTypeName);

	/// <summary>
	/// Gets the default value of an option.
	/// </summary>
	public static T GetDefault<T> (ISettingsService settings, ToolOption option)
		=> GetTypedSetting (settings, option.DefaultKey, (T) option.FactoryDefault);

	public static void SetDefault<T> (ISettingsService settings, ToolOption option, T value) where T : notnull
	{
		if (value.GetType () != option.FactoryDefault.GetType ())
			throw new ArgumentException ($"The option {option.Id} requires a value of type {option.FactoryDefault.GetType ()}", nameof (value));

		settings.PutSetting (option.DefaultKey, value);
	}

	/// <summary>
	/// Copies the default values to the settings of all tools.
	/// This needs to be called before the tools are created.
	/// </summary>
	public static void Apply (ISettingsService settings)
	{
		foreach (ToolOption option in AllOptions) {

			object value = GetDefault<object> (settings, option);

			foreach (string key in option.SettingKeys)
				settings.PutSetting (key, value);
		}
	}

	/// <summary>
	/// Uses the current values of the toolbar items as the new default values.
	/// If several tools have the same option, the value of the current tool is preferred.
	/// The tools must have stored their current values in the settings before.
	/// </summary>
	public static void LoadFromToolBar (ISettingsService settings, BaseTool? currentTool)
	{
		if (currentTool is not null)
			SetDefaultTool (settings, currentTool.GetType ().Name);

		string? prefix = currentTool?.GetType ().Name.ToLowerInvariant ();

		foreach (ToolOption option in AllOptions) {

			string key =
				option.SettingKeys.FirstOrDefault (k => prefix is not null && k.StartsWith (prefix + "-"))
				?? option.SettingKeys[0];

			settings.PutSetting (
				option.DefaultKey,
				GetTypedSetting (settings, key, option.FactoryDefault));
		}
	}

	/// <summary>
	/// Restores the default tool and the default values that the application was delivered with.
	/// </summary>
	public static void Reset (ISettingsService settings)
	{
		SetDefaultTool (settings, FactoryDefaultTool);

		foreach (ToolOption option in AllOptions)
			settings.PutSetting (option.DefaultKey, option.FactoryDefault);
	}

	/// <summary>
	/// Ignores a stored value if it has an unexpected type.
	/// </summary>
	private static T GetTypedSetting<T> (ISettingsService settings, string key, T defaultValue)
	{
		object value = settings.GetSetting<object> (key, defaultValue!);
		return value.GetType () == defaultValue!.GetType () ? (T) value : defaultValue;
	}

	private static string Prefix<T> () where T : BaseTool
		=> typeof (T).Name.ToLowerInvariant ();

	private static ImmutableArray<(string, int)> CreateChoices (params string[] labels)
		=> labels.Select ((label, index) => (label, index)).ToImmutableArray ();

	private static ImmutableArray<ToolOption> CreateOptions ()
	{
		ImmutableArray<string> brushAndShapeTools = [.. brush_tools, .. shape_tools];

		ImmutableArray<string> antialiasedTools = [
			.. brushAndShapeTools,
			Prefix<TextTool> (),
		];

		ImmutableArray<string> blendingTools = [
			Prefix<PaintBrushTool> (),
			Prefix<PencilTool> (),
			Prefix<PaintBucketTool> (),
			Prefix<GradientTool> (),
			Prefix<TextTool> (),
			Prefix<FreeformShapeTool> (),
			Prefix<CloneStampTool> (),
			.. shape_tools,
		];

		return [
			// --- Brush and fill

			new () {
				Id = "brush-width",
				Section = ToolOptionSection.BrushAndFill,
				Kind = ToolOptionKind.Number,
				Label = Translations.GetString ("Brush width"),
				FactoryDefault = BaseTool.DEFAULT_BRUSH_WIDTH,
				SettingKeys = [.. brushAndShapeTools.Select (SettingNames.BrushWidth)],
				Minimum = 1,
				Maximum = 2000,
			},
			new () {
				Id = "brush-hardness",
				Section = ToolOptionSection.BrushAndFill,
				Kind = ToolOptionKind.Number,
				Label = Translations.GetString ("Hardness (%)"),
				FactoryDefault = BaseBrushTool.DEFAULT_HARDNESS,
				SettingKeys = [.. brush_tip_tools.Select (SettingNames.BrushHardness)],
				Minimum = 0,
				Maximum = 100,
			},
			new () {
				Id = "brush-spacing",
				Section = ToolOptionSection.BrushAndFill,
				Kind = ToolOptionKind.Number,
				Label = Translations.GetString ("Spacing (%)"),
				FactoryDefault = BaseBrushTool.DEFAULT_SPACING,
				SettingKeys = [.. brush_tip_tools.Select (SettingNames.BrushSpacing)],
				Minimum = BaseBrushTool.MINIMUM_SPACING,
				Maximum = BaseBrushTool.MAXIMUM_SPACING,
			},

			new () {
				Id = "fill-pattern",
				Section = ToolOptionSection.BrushAndFill,
				Kind = ToolOptionKind.Choice,
				Label = Translations.GetString ("Fill"),
				FactoryDefault = 0,
				SettingKeys = [
					SettingNames.FillPattern (Prefix<PaintBrushTool> ()),
					SettingNames.FillPattern (Prefix<EraserTool> ()),
					SettingNames.FillPattern (Prefix<PaintBucketTool> ()),
					SettingNames.FillPattern (Prefix<TextTool> ()),
					SettingNames.FillPattern (Prefix<FreeformShapeTool> ()),
					.. shape_tools.Select (SettingNames.FillPattern),
				],
				Choices = CreateChoices ([.. HatchPatternExtensions.Choices.Select (HatchPatternExtensions.GetLabel)]),
			},

			// --- Shape and style

			new () {
				Id = "shape",
				Section = ToolOptionSection.ShapeAndStyle,
				Kind = ToolOptionKind.Choice,
				Label = Translations.GetString ("Shape"),
				FactoryDefault = 0,
				SettingKeys = [SettingNames.SHAPES_SHAPE],
				Choices = CreateChoices ([.. BuiltInShapes.All.Select (shape => shape.Name)]),
			},
			new () {
				Id = "shape-fill-style",
				Section = ToolOptionSection.ShapeAndStyle,
				Kind = ToolOptionKind.Choice,
				Label = Translations.GetString ("Fill Style"),
				FactoryDefault = 0,
				SettingKeys = [
					.. shape_tools.Select (SettingNames.FillStyle),
					SettingNames.FREEFORM_SHAPE_FILL_TYPE,
				],
				Choices = CreateChoices (
					Translations.GetString ("Outline Shape"),
					Translations.GetString ("Fill Shape"),
					Translations.GetString ("Fill and Outline Shape")),
			},
			new () {
				Id = "corner-radius",
				Section = ToolOptionSection.ShapeAndStyle,
				Kind = ToolOptionKind.Number,
				Label = Translations.GetString ("Corner size"),
				FactoryDefault = 10,
				SettingKeys = [
					SettingNames.Radius (Prefix<ShapesTool> ()),
					SettingNames.Radius (Prefix<RoundedRectangleTool> ()),
				],
				Minimum = 0,
				Maximum = 2000,
			},
			new () {
				Id = "dash-pattern",
				Section = ToolOptionSection.ShapeAndStyle,
				Kind = ToolOptionKind.DashPattern,
				Label = Translations.GetString ("Dash"),
				FactoryDefault = "-",
				SettingKeys = [
					.. shape_tools.Select (SettingNames.DashPattern),
					SettingNames.FREEFORM_SHAPE_DASH_PATTERN,
				],
			},
			new () {
				Id = "arrow-start",
				Section = ToolOptionSection.ShapeAndStyle,
				Kind = ToolOptionKind.Switch,
				Label = Translations.GetString ("Arrow at the start of lines"),
				FactoryDefault = false,
				SettingKeys = [SettingNames.Arrow1 (Prefix<LineCurveTool> ())],
			},
			new () {
				Id = "arrow-end",
				Section = ToolOptionSection.ShapeAndStyle,
				Kind = ToolOptionKind.Switch,
				Label = Translations.GetString ("Arrow at the end of lines"),
				FactoryDefault = false,
				SettingKeys = [SettingNames.Arrow2 (Prefix<LineCurveTool> ())],
			},

			// --- Selection

			new () {
				Id = "selection-mode",
				Section = ToolOptionSection.Selection,
				Kind = ToolOptionKind.Choice,
				Label = Translations.GetString ("Selection mode"),
				FactoryDefault = 0,
				SettingKeys = [SELECTION_COMBINE_MODE],
				Choices = CreateChoices (
					Translations.GetString ("Replace"),
					Translations.GetString ("Union"),
					Translations.GetString ("Exclude"),
					Translations.GetString ("Xor"),
					Translations.GetString ("Intersect")),
			},
			new () {
				Id = "lasso-mode",
				Section = ToolOptionSection.Selection,
				Kind = ToolOptionKind.Choice,
				Label = Translations.GetString ("Lasso mode"),
				FactoryDefault = 0,
				SettingKeys = [SettingNames.LASSO_MODE],
				Choices = CreateChoices (
					Translations.GetString ("Freeform"),
					Translations.GetString ("Polygon")),
			},

			new () {
				Id = "selection-quality",
				Section = ToolOptionSection.Selection,
				Kind = ToolOptionKind.Choice,
				Label = Translations.GetString ("Selection quality"),
				FactoryDefault = 0,
				SettingKeys = [SELECTION_QUALITY],
				Choices = CreateChoices (
					Translations.GetString ("Antialiased"),
					Translations.GetString ("Pixelated")),
			},
			new () {
				Id = "selection-size",
				Section = ToolOptionSection.Selection,
				Kind = ToolOptionKind.Choice,
				Label = Translations.GetString ("Selection size"),
				FactoryDefault = 0,
				SettingKeys = [.. constrained_selection_tools.Select (SettingNames.SelectionConstraintMode)],
				Choices = CreateChoices ([.. SelectionConstraintBox.ModeLabels]),
			},
			.. CreateConstraintOptions (),
			new () {
				Id = "move-pixels-sampling",
				Section = ToolOptionSection.Selection,
				Kind = ToolOptionKind.Choice,
				Label = Translations.GetString ("Sampling of moved pixels"),
				FactoryDefault = TransformSamplingExtensions.All.IndexOf (TransformSampling.Bicubic),
				SettingKeys = [SettingNames.MOVE_PIXELS_SAMPLING],
				Choices = CreateChoices ([.. TransformSamplingExtensions.All.Select (sampling => sampling.GetLabel ())]),
			},

			// --- Text

			new () {
				Id = "text-font",
				Section = ToolOptionSection.Text,
				Kind = ToolOptionKind.Font,
				Label = Translations.GetString ("Font"),
				FactoryDefault = "Sans 12",
				SettingKeys = [SettingNames.TEXT_FONT],
			},
			new () {
				Id = "text-bold",
				Section = ToolOptionSection.Text,
				Kind = ToolOptionKind.Switch,
				Label = Translations.GetString ("Bold"),
				FactoryDefault = false,
				SettingKeys = [SettingNames.TEXT_BOLD],
			},
			new () {
				Id = "text-italic",
				Section = ToolOptionSection.Text,
				Kind = ToolOptionKind.Switch,
				Label = Translations.GetString ("Italic"),
				FactoryDefault = false,
				SettingKeys = [SettingNames.TEXT_ITALIC],
			},
			new () {
				Id = "text-underline",
				Section = ToolOptionSection.Text,
				Kind = ToolOptionKind.Switch,
				Label = Translations.GetString ("Underline"),
				FactoryDefault = false,
				SettingKeys = [SettingNames.TEXT_UNDERLINE],
			},
			new () {
				Id = "text-strikethrough",
				Section = ToolOptionSection.Text,
				Kind = ToolOptionKind.Switch,
				Label = Translations.GetString ("Strikethrough"),
				FactoryDefault = false,
				SettingKeys = [SettingNames.TEXT_STRIKETHROUGH],
			},
			new () {
				Id = "text-alignment",
				Section = ToolOptionSection.Text,
				Kind = ToolOptionKind.Choice,
				Label = Translations.GetString ("Alignment"),
				FactoryDefault = (int) TextAlignment.Left,
				SettingKeys = [SettingNames.TEXT_ALIGNMENT],
				Choices = [
					(Translations.GetString ("Left Align"), (int) TextAlignment.Left),
					(Translations.GetString ("Center Align"), (int) TextAlignment.Center),
					(Translations.GetString ("Right Align"), (int) TextAlignment.Right),
				],
			},
			new () {
				Id = "text-style",
				Section = ToolOptionSection.Text,
				Kind = ToolOptionKind.Choice,
				Label = Translations.GetString ("Text Style"),
				FactoryDefault = 0,
				SettingKeys = [SettingNames.TEXT_STYLE],
				Choices = CreateChoices (
					Translations.GetString ("Normal"),
					Translations.GetString ("Normal and Outline"),
					Translations.GetString ("Outline"),
					Translations.GetString ("Fill Background")),
			},
			new () {
				Id = "text-outline-width",
				Section = ToolOptionSection.Text,
				Kind = ToolOptionKind.Number,
				Label = Translations.GetString ("Outline width"),
				FactoryDefault = 2,
				SettingKeys = [SettingNames.TEXT_OUTLINE_WIDTH],
				Minimum = 1,
				Maximum = 2000,
			},

			// --- Gradient

			new () {
				Id = "gradient-type",
				Section = ToolOptionSection.Gradient,
				Kind = ToolOptionKind.Choice,
				Label = Translations.GetString ("Gradient"),
				FactoryDefault = 0,
				SettingKeys = [SettingNames.GRADIENT_TYPE],
				Choices = CreateChoices (
					Translations.GetString ("Linear Gradient"),
					Translations.GetString ("Linear Reflected Gradient"),
					Translations.GetString ("Linear Diamond Gradient"),
					Translations.GetString ("Radial Gradient"),
					Translations.GetString ("Conical Gradient"),
					Translations.GetString ("Spiral Gradient (Clockwise)"),
					Translations.GetString ("Spiral Gradient (Counterclockwise)")),
			},
			new () {
				Id = "gradient-repeat-mode",
				Section = ToolOptionSection.Gradient,
				Kind = ToolOptionKind.Choice,
				Label = Translations.GetString ("Repeat"),
				FactoryDefault = 0,
				SettingKeys = [SettingNames.GRADIENT_REPEAT_MODE],
				Choices = CreateChoices (
					Translations.GetString ("No Repeat"),
					Translations.GetString ("Repeat Wrapped"),
					Translations.GetString ("Repeat Reflected")),
			},
			new () {
				Id = "gradient-color-mode",
				Section = ToolOptionSection.Gradient,
				Kind = ToolOptionKind.Choice,
				Label = Translations.GetString ("Mode"),
				FactoryDefault = 0,
				SettingKeys = [SettingNames.GRADIENT_COLOR_MODE],
				Choices = CreateChoices (
					Translations.GetString ("Color Mode"),
					Translations.GetString ("Transparency Mode")),
			},

			// --- Magic wand, paint bucket and recolor

			new () {
				Id = "flood-mode",
				Section = ToolOptionSection.FloodAndRecolor,
				Kind = ToolOptionKind.Choice,
				Label = Translations.GetString ("Flood Mode"),
				FactoryDefault = 0,
				SettingKeys = [.. flood_tools.Select (SettingNames.FloodToolFillMode)],
				Choices = CreateChoices (
					Translations.GetString ("Contiguous"),
					Translations.GetString ("Global")),
			},
			new () {
				Id = "tolerance",
				Section = ToolOptionSection.FloodAndRecolor,
				Kind = ToolOptionKind.Number,
				Label = Translations.GetString ("Tolerance"),
				FactoryDefault = 50,
				SettingKeys = [
					.. flood_tools.Select (SettingNames.FloodToolFillTolerance),
					SettingNames.RECOLOR_TOLERANCE,
				],
			},

			// --- Color picker

			new () {
				Id = "color-picker-after-select",
				Section = ToolOptionSection.ColorPicker,
				Kind = ToolOptionKind.Choice,
				Label = Translations.GetString ("After select"),
				FactoryDefault = 0,
				SettingKeys = [SettingNames.COLOR_PICKER_TOOL_SELECTION],
				Choices = CreateChoices (
					Translations.GetString ("Do not switch tool"),
					Translations.GetString ("Switch to previous tool"),
					Translations.GetString ("Switch to Pencil tool")),
			},

			// --- Sampling

			new () {
				Id = "sample-source",
				Section = ToolOptionSection.Sampling,
				Kind = ToolOptionKind.Choice,
				Label = Translations.GetString ("Sampling"),
				FactoryDefault = 0,
				SettingKeys = [SettingNames.COLOR_PICKER_SAMPLE_TYPE, .. flood_tools.Select (SettingNames.FloodToolSampling)],
				Choices = CreateChoices (
					Translations.GetString ("Layer"),
					Translations.GetString ("Image")),
			},
			new () {
				Id = "sample-size",
				Section = ToolOptionSection.Sampling,
				Kind = ToolOptionKind.Choice,
				Label = Translations.GetString ("Sample size"),
				FactoryDefault = 0,
				SettingKeys = [SettingNames.COLOR_PICKER_SAMPLE_SIZE],
				Choices = CreateChoices (
					Translations.GetString ("Single Pixel"),
					Translations.GetString ("3 x 3 Region"),
					Translations.GetString ("5 x 5 Region"),
					Translations.GetString ("7 x 7 Region"),
					Translations.GetString ("9 x 9 Region")),
			},

			// --- Options

			new () {
				Id = "antialiasing",
				Section = ToolOptionSection.Options,
				Kind = ToolOptionKind.Choice,
				Label = Translations.GetString ("Antialiasing"),
				FactoryDefault = 0,
				SettingKeys = [.. antialiasedTools.Select (tool => $"{tool}-antialias")],
				Choices = CreateChoices (
					Translations.GetString ("Antialiasing On"),
					Translations.GetString ("Antialiasing Off")),
			},
			new () {
				Id = "path-smoothing",
				Section = ToolOptionSection.Options,
				Kind = ToolOptionKind.Choice,
				Label = Translations.GetString ("Path of brush strokes"),
				FactoryDefault = 0,
				SettingKeys = [.. brush_tip_tools.Select (SettingNames.PathSmoothing)],
				Choices = CreateChoices (
					Translations.GetString ("Smooth Path"),
					Translations.GetString ("Exact Path")),
			},
			new () {
				Id = "pen-pressure",
				Section = ToolOptionSection.Options,
				Kind = ToolOptionKind.Choice,
				Label = Translations.GetString ("Pen pressure"),
				FactoryDefault = 0,
				SettingKeys = [.. brush_tip_tools.Select (SettingNames.PenPressure)],
				Choices = CreateChoices (
					Translations.GetString ("Pen Pressure Changes the Brush Width"),
					Translations.GetString ("Ignore Pen Pressure")),
			},
			new () {
				Id = "blending",
				Section = ToolOptionSection.Options,
				Kind = ToolOptionKind.Choice,
				Label = Translations.GetString ("Blending"),
				FactoryDefault = 0,
				SettingKeys = [.. blendingTools.Select (tool => $"{tool}-alpha-blend")],
				Choices = CreateChoices ([.. ToolBlending.Modes.Select (ToolBlending.GetLabel)]),
			},
		];
	}

	private static IEnumerable<ToolOption> CreateConstraintOptions ()
	{
		yield return Create ("selection-ratio-width", Translations.GetString ("Width of the fixed ratio"), SelectionConstraintBox.DEFAULT_RATIO_WIDTH, tool => SettingNames.SelectionConstraintRatio (tool, "width"));
		yield return Create ("selection-ratio-height", Translations.GetString ("Height of the fixed ratio"), SelectionConstraintBox.DEFAULT_RATIO_HEIGHT, tool => SettingNames.SelectionConstraintRatio (tool, "height"));
		yield return Create ("selection-size-width", Translations.GetString ("Width of the fixed size"), SelectionConstraintBox.DEFAULT_SIZE, tool => SettingNames.SelectionConstraintSize (tool, "width"));
		yield return Create ("selection-size-height", Translations.GetString ("Height of the fixed size"), SelectionConstraintBox.DEFAULT_SIZE, tool => SettingNames.SelectionConstraintSize (tool, "height"));

		static ToolOption Create (string id, string label, int factoryDefault, Func<string, string> getKey) => new () {
			Id = id,
			Section = ToolOptionSection.Selection,
			Kind = ToolOptionKind.Number,
			Label = label,
			FactoryDefault = factoryDefault,
			SettingKeys = [.. constrained_selection_tools.Select (getKey)],
			Minimum = 1,
			Maximum = SelectionConstraintBox.MAXIMUM,
		};
	}

	// These belong to SelectionModeHandler in Pinta.Core
	private const string SELECTION_COMBINE_MODE = "selection-combine-mode";
	private const string SELECTION_QUALITY = "selection-quality";
}
