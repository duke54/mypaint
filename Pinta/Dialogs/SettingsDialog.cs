using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Pinta.Core;
using Pinta.Gui.Widgets;
using Pinta.Tools;

namespace Pinta;

/// <summary>
/// The Settings window with the pages "User Interface", "Canvas" and "Tools".
/// All changes take effect immediately, unless noted otherwise.
/// </summary>
internal sealed class SettingsDialog
{
	private readonly PreferencesManager preferences;
	private readonly SettingsManager settings;
	private readonly ToolManager tools;
	private readonly PaintBrushManager paint_brushes;

	private readonly Adw.Window window;

	/// <summary>
	/// Functions that update the widgets of the Tools page from the stored default values.
	/// </summary>
	private readonly List<Action> tool_option_updates = [];
	private bool updating_tool_options = false;

	internal event EventHandler? Closed;

	internal SettingsDialog (
		ChromeManager chrome,
		PreferencesManager preferences,
		SettingsManager settings,
		ToolManager tools,
		PaintBrushManager paintBrushes)
	{
		this.preferences = preferences;
		this.settings = settings;
		this.tools = tools;
		paint_brushes = paintBrushes;

		window = Adw.Window.New ();

		Gtk.Stack pages = new () {
			Hexpand = true,
			Vexpand = true,
		};

		Gtk.ListBox sidebar = new () {
			SelectionMode = Gtk.SelectionMode.Browse,
			WidthRequest = 190,
			Vexpand = true,
		};
		sidebar.AddCssClass ("navigation-sidebar");

		ImmutableArray<(string Name, string Title, string Icon, Gtk.Widget Page)> pageList = [
			("ui", Translations.GetString ("User Interface"), Resources.Icons.Settings, CreateUserInterfacePage ()),
			("canvas", Translations.GetString ("Canvas"), Resources.StandardIcons.ImageGeneric, CreateCanvasPage ()),
			("tools", Translations.GetString ("Tools"), Resources.Icons.ToolPaintBrush, CreateToolsPage ()),
		];

		foreach (var (name, title, icon, page) in pageList) {
			pages.AddNamed (page, name);
			sidebar.Append (CreateSidebarRow (title, icon));
		}

		sidebar.OnRowSelected += (_, args) => {
			if (args.Row is Gtk.ListBoxRow row)
				pages.SetVisibleChildName (pageList[row.GetIndex ()].Name);
		};
		sidebar.SelectRow (sidebar.GetRowAtIndex (0));

		Gtk.Box content = Gtk.Box.New (Gtk.Orientation.Horizontal, 0);
		content.Append (sidebar);
		content.Append (Gtk.Separator.New (Gtk.Orientation.Vertical));
		content.Append (pages);

		Gtk.Button closeButton = Gtk.Button.NewWithLabel (Translations.GetString ("Close"));
		closeButton.Halign = Gtk.Align.End;
		closeButton.WidthRequest = 90;
		closeButton.SetAllMargins (8);
		closeButton.OnClicked += (_, _) => window.Close ();

		Adw.ToolbarView layout = Adw.ToolbarView.New ();
		layout.AddTopBar (Adw.HeaderBar.New ());
		layout.SetContent (content);
		layout.AddBottomBar (closeButton);
		layout.BottomBarStyle = Adw.ToolbarStyle.RaisedBorder;

		// Close the window with the Escape key
		Gtk.EventControllerKey keyController = Gtk.EventControllerKey.New ();
		keyController.OnKeyPressed += (_, args) => {
			if (args.GetKey ().Value != Gdk.Constants.KEY_Escape)
				return false;

			window.Close ();
			return true;
		};

		window.Title = Translations.GetString ("Settings");
		window.TransientFor = chrome.MainWindow;
		window.Modal = true;
		window.DefaultWidth = 780;
		window.DefaultHeight = 620;
		window.SetContent (layout);
		window.AddController (keyController);
		window.OnCloseRequest += (_, _) => {
			Closed?.Invoke (this, EventArgs.Empty);
			return false;
		};
	}

	internal void Present () => window.Present ();

	private static Gtk.Box CreateSidebarRow (string title, string icon)
	{
		Gtk.Label label = Gtk.Label.New (title);
		label.Halign = Gtk.Align.Start;

		Gtk.Box row = Gtk.Box.New (Gtk.Orientation.Horizontal, 10);
		row.MarginTop = row.MarginBottom = 6;
		row.Append (Gtk.Image.NewFromIconName (icon));
		row.Append (label);
		return row;
	}

	#region Pages

	private Adw.PreferencesPage CreateUserInterfacePage ()
	{
		Adw.PreferencesGroup behavior = Adw.PreferencesGroup.New ();

		behavior.Add (CreateSwitchRow (
			Translations.GetString ("Animations"),
			preferences.EnableAnimations,
			value => preferences.EnableAnimations = value));

		behavior.Add (CreateSwitchRow (
			Translations.GetString ("Translucent windows"),
			preferences.TranslucentWindows,
			value => preferences.TranslucentWindows = value));

		behavior.Add (CreateSwitchRow (
			Translations.GetString ("Scrolling past the edge of the image (overscroll)"),
			preferences.Overscroll,
			value => preferences.Overscroll = value));

		behavior.Add (CreateSwitchRow (
			Translations.GetString ("Auto-scroll when drawing at the edge of the window"),
			preferences.AutoScroll,
			value => preferences.AutoScroll = value));

		behavior.Add (CreateSwitchRow (
			Translations.GetString ("Auto-select nearest visible layer after hiding a layer"),
			preferences.AutoSelectVisibleLayer,
			value => preferences.AutoSelectVisibleLayer = value));

		Adw.PreferencesGroup appearance = Adw.PreferencesGroup.New ();

		UserInterfaceColorScheme[] schemes = [UserInterfaceColorScheme.Light, UserInterfaceColorScheme.Dark];

		appearance.Add (CreateChoiceRow (
			Translations.GetString ("Color Scheme"),
			subtitle: null,
			[Translations.GetString ("Light"), Translations.GetString ("Dark")],
			Array.IndexOf (schemes, preferences.ColorScheme),
			index => preferences.ColorScheme = schemes[index]));

		appearance.Add (CreateLanguageRow ());

		Adw.PreferencesPage page = Adw.PreferencesPage.New ();
		page.Add (behavior);
		page.Add (appearance);
		return page;
	}

	private Adw.ComboRow CreateLanguageRow ()
	{
		// The texts in the source code are English.
		IEnumerable<string> translated = Translations.GetAvailableLanguages (
			MainClass.TranslationDomain,
			MainClass.GetLocaleDirectory ());

		List<(string Code, string Name)> languages = [
			(string.Empty, Translations.GetString ("System default")),
			.. translated
				.Append ("en")
				.Select (code => (code, Translations.GetLanguageName (code)))
				.OrderBy (language => language.Item2, StringComparer.CurrentCultureIgnoreCase),
		];

		int selected = languages.FindIndex (language => language.Code == preferences.Language);

		return CreateChoiceRow (
			Translations.GetString ("Language"),
			Translations.GetString ("Changing the language requires a restart of Peters Paint."),
			languages.Select (language => language.Name).ToArray (),
			Math.Max (0, selected),
			index => preferences.Language = languages[index].Code);
	}

	private Adw.PreferencesPage CreateCanvasPage ()
	{
		// --- Shadow

		Adw.PreferencesGroup shadow = Adw.PreferencesGroup.New ();

		shadow.Add (CreateSwitchRow (
			Translations.GetString ("Draw a shadow around the canvas"),
			preferences.CanvasShadow,
			value => preferences.CanvasShadow = value));

		// --- Border color

		Gtk.ColorDialog colorDialog = Gtk.ColorDialog.New ();
		colorDialog.WithAlpha = false;
		colorDialog.Modal = true;

		Gtk.ColorDialogButton colorButton = Gtk.ColorDialogButton.New (colorDialog);
		colorButton.Valign = Gtk.Align.Center;
		colorButton.Rgba = ToRgba (preferences.CanvasBorderColor);
		Gtk.ColorDialogButton.RgbaPropertyDefinition.Notify (colorButton, (_, _) => {
			Gdk.RGBA rgba = colorButton.Rgba!;
			preferences.CanvasBorderColor = new Cairo.Color (rgba.Red, rgba.Green, rgba.Blue);
		});

		Adw.ActionRow colorRow = Adw.ActionRow.New ();
		colorRow.Title = Translations.GetString ("Color");
		colorRow.Sensitive = preferences.UseCustomCanvasBorderColor;
		colorRow.AddSuffix (colorButton);
		colorRow.AddSuffix (CreateResetButton (() => colorButton.Rgba = ToRgba (PreferencesManager.DefaultCanvasBorderColor)));

		Adw.PreferencesGroup border = Adw.PreferencesGroup.New ();

		border.Add (CreateSwitchRow (
			Translations.GetString ("Use a custom color for the canvas border"),
			preferences.UseCustomCanvasBorderColor,
			value => {
				preferences.UseCustomCanvasBorderColor = value;
				colorRow.Sensitive = value;
			}));
		border.Add (colorRow);

		// --- Checkerboard

		Gtk.Scale brightnessScale = Gtk.Scale.NewWithRange (Gtk.Orientation.Horizontal, 0, 100, 1);
		brightnessScale.DrawValue = true;
		brightnessScale.ValuePos = Gtk.PositionType.Left;
		brightnessScale.WidthRequest = 220;
		brightnessScale.Valign = Gtk.Align.Center;
		brightnessScale.SetValue (preferences.CheckerboardBrightness);
		brightnessScale.OnValueChanged += (_, _) => preferences.CheckerboardBrightness = (int) Math.Round (brightnessScale.GetValue ());

		Adw.ActionRow brightnessRow = Adw.ActionRow.New ();
		brightnessRow.Title = Translations.GetString ("Transparency Checkerboard Brightness");
		brightnessRow.TitleLines = 2;
		brightnessRow.AddSuffix (brightnessScale);
		brightnessRow.AddSuffix (CreateResetButton (() => brightnessScale.SetValue (PreferencesManager.DEFAULT_CHECKERBOARD_BRIGHTNESS)));

		Adw.PreferencesGroup checkerboard = Adw.PreferencesGroup.New ();
		checkerboard.Add (brightnessRow);

		// ---

		Adw.PreferencesPage page = Adw.PreferencesPage.New ();
		page.Add (shadow);
		page.Add (border);
		page.Add (checkerboard);
		return page;
	}

	private Adw.PreferencesPage CreateToolsPage ()
	{
		Gtk.Button loadButton = Gtk.Button.NewWithLabel (Translations.GetString ("Load From Toolbar"));
		loadButton.OnClicked += (_, _) => {
			settings.CollectSettings (); // Stores the current values of the toolbar items
			ToolDefaults.LoadFromToolBar (settings, tools.CurrentTool);
			UpdateToolOptions ();
		};

		Gtk.Button resetButton = Gtk.Button.NewWithLabel (Translations.GetString ("Reset"));
		resetButton.OnClicked += (_, _) => {
			ToolDefaults.Reset (settings);
			UpdateToolOptions ();
		};

		Gtk.Box buttons = Gtk.Box.New (Gtk.Orientation.Horizontal, 8);
		buttons.MarginTop = 12;
		buttons.Append (loadButton);
		buttons.Append (resetButton);

		Adw.PreferencesGroup general = Adw.PreferencesGroup.New ();
		general.Description = Translations.GetString (
			"Choose the tool that is active when Peters Paint starts, and the default values of the toolbar items. The defaults apply the next time Peters Paint starts.");
		general.Add (CreateDefaultToolRow ());
		general.Add (buttons);

		Adw.PreferencesPage page = Adw.PreferencesPage.New ();
		page.Add (general);
		page.Add (CreateObjectLayersGroup ());

		var sections =
			ToolDefaults.Options
			.Prepend (ToolDefaults.CreateBrushTypeOption (paint_brushes))
			.GroupBy (option => option.Section)
			.OrderBy (section => section.Key);

		foreach (var section in sections) {

			Adw.PreferencesGroup group = Adw.PreferencesGroup.New ();
			group.Title = GetSectionTitle (section.Key);

			foreach (ToolOption option in section)
				group.Add (CreateToolOptionRow (option));

			page.Add (group);
		}

		return page;
	}

	private Adw.PreferencesGroup CreateObjectLayersGroup ()
	{
		Adw.SwitchRow row = CreateSwitchRow (
			Translations.GetString ("Create a new layer for each text and shape"),
			preferences.SeparateObjectLayers,
			value => preferences.SeparateObjectLayers = value);

		row.Subtitle = Translations.GetString (
			"If this is off, they are drawn on the current layer. After the editing has ended, only a text or shape that is alone on its layer can be changed again.");

		Adw.PreferencesGroup group = Adw.PreferencesGroup.New ();
		group.Title = Translations.GetString ("Text and Shapes");
		group.Add (row);
		return group;
	}

	private static string GetSectionTitle (ToolOptionSection section) => section switch {
		ToolOptionSection.BrushAndFill => Translations.GetString ("Brush and Fill"),
		ToolOptionSection.ShapeAndStyle => Translations.GetString ("Shape and Style"),
		ToolOptionSection.Selection => Translations.GetString ("Selection"),
		ToolOptionSection.Text => Translations.GetString ("Text"),
		ToolOptionSection.Gradient => Translations.GetString ("Gradient"),
		ToolOptionSection.FloodAndRecolor => Translations.GetString ("Magic Wand, Paint Bucket and Recolor"),
		ToolOptionSection.ColorPicker => Translations.GetString ("Color Picker"),
		ToolOptionSection.Sampling => Translations.GetString ("Sampling"),
		ToolOptionSection.Options => Translations.GetString ("Options"),
		_ => throw new ArgumentOutOfRangeException (nameof (section)),
	};

	#endregion

	#region Tool options

	private void UpdateToolOptions ()
	{
		updating_tool_options = true;

		foreach (Action update in tool_option_updates)
			update ();

		updating_tool_options = false;
	}

	private void SetToolOption<T> (ToolOption option, T value) where T : notnull
	{
		if (!updating_tool_options)
			ToolDefaults.SetDefault (settings, option, value);
	}

	private Adw.ComboRow CreateDefaultToolRow ()
	{
		List<BaseTool> toolList = tools.ToList ();

		int GetSelectedIndex ()
		{
			string name = ToolDefaults.GetDefaultTool (settings);
			int index = toolList.FindIndex (tool => tool.GetType ().Name == name);
			return index >= 0 ? index : toolList.FindIndex (tool => tool.GetType ().Name == ToolDefaults.FactoryDefaultTool);
		}

		Adw.ComboRow row = CreateChoiceRow (
			Translations.GetString ("Default tool"),
			subtitle: null,
			toolList.Select (tool => tool.Name).ToArray (),
			GetSelectedIndex (),
			index => {
				if (!updating_tool_options)
					ToolDefaults.SetDefaultTool (settings, toolList[index].GetType ().Name);
			});

		tool_option_updates.Add (() => row.Selected = (uint) GetSelectedIndex ());

		return row;
	}

	private Gtk.Widget CreateToolOptionRow (ToolOption option) => option.Kind switch {
		ToolOptionKind.Choice => CreateToolChoiceRow (option),
		ToolOptionKind.Number => CreateToolNumberRow (option),
		ToolOptionKind.Switch => CreateToolSwitchRow (option),
		ToolOptionKind.Font => CreateToolFontRow (option),
		ToolOptionKind.DashPattern => CreateToolDashPatternRow (option),
		_ => throw new ArgumentOutOfRangeException (nameof (option)),
	};

	private Adw.ComboRow CreateToolChoiceRow (ToolOption option)
	{
		int GetSelectedIndex ()
		{
			int value = ToolDefaults.GetDefault<int> (settings, option);
			for (int i = 0; i < option.Choices.Length; i++)
				if (option.Choices[i].Value == value)
					return i;
			return 0;
		}

		Adw.ComboRow row = CreateChoiceRow (
			option.Label,
			subtitle: null,
			option.Choices.Select (choice => choice.Label).ToArray (),
			GetSelectedIndex (),
			index => SetToolOption (option, option.Choices[index].Value));

		tool_option_updates.Add (() => row.Selected = (uint) GetSelectedIndex ());

		return row;
	}

	private Adw.SpinRow CreateToolNumberRow (ToolOption option)
	{
		Adw.SpinRow row = Adw.SpinRow.NewWithRange (option.Minimum, option.Maximum, 1);
		row.Title = option.Label;
		row.Value = ToolDefaults.GetDefault<int> (settings, option);

		Adw.SpinRow.ValuePropertyDefinition.Notify (row, (_, _) => SetToolOption (option, (int) Math.Round (row.Value)));
		tool_option_updates.Add (() => row.Value = ToolDefaults.GetDefault<int> (settings, option));

		return row;
	}

	private Adw.SwitchRow CreateToolSwitchRow (ToolOption option)
	{
		Adw.SwitchRow row = CreateSwitchRow (
			option.Label,
			ToolDefaults.GetDefault<bool> (settings, option),
			value => SetToolOption (option, value));

		tool_option_updates.Add (() => row.Active = ToolDefaults.GetDefault<bool> (settings, option));

		return row;
	}

	private Adw.ActionRow CreateToolFontRow (ToolOption option)
	{
		TextFormat GetFont ()
			=> TextFormat.FromFontDescription (ToolDefaults.GetDefault<string> (settings, option));

		TextFormat font = GetFont ();

		FontPicker picker = new (font.FontName) { Valign = Gtk.Align.Center };

		Gtk.SpinButton size = Gtk.SpinButton.NewWithRange (1, 2000, 1);
		size.Valign = Gtk.Align.Center;
		size.TooltipText = Translations.GetString ("Font size");
		size.Value = font.FontSize;

		void Update ()
		{
			TextFormat changed = GetFont ();
			picker.SelectedFont = changed.FontName;
			size.Value = changed.FontSize;
		}

		void Save ()
		{
			TextFormat changed = new () { FontName = picker.SelectedFont, FontSize = size.Value };

			if (changed.CreateFontDescription ().ToString () is string description)
				SetToolOption (option, description);
		}

		picker.SelectedFontChanged += (_, _) => Save ();
		size.OnValueChanged += (_, _) => Save ();
		tool_option_updates.Add (Update);

		Adw.ActionRow row = Adw.ActionRow.New ();
		row.Title = option.Label;
		row.AddSuffix (picker);
		row.AddSuffix (size);
		return row;
	}

	private Adw.ActionRow CreateToolDashPatternRow (ToolOption option)
	{
		ToolBarComboBox comboBox = new (150, 0, true, [.. DashPatternBox.Presets]);
		comboBox.Valign = Gtk.Align.Center;

		void UpdateText ()
			=> comboBox.ComboBox.GetEntry ().SetText (ToolDefaults.GetDefault<string> (settings, option));

		UpdateText ();
		comboBox.ComboBox.OnChanged += (_, _) => SetToolOption (option, comboBox.ComboBox.GetActiveText () ?? string.Empty);
		tool_option_updates.Add (UpdateText);

		Adw.ActionRow row = Adw.ActionRow.New ();
		row.Title = option.Label;
		row.AddSuffix (comboBox);
		return row;
	}

	#endregion

	#region Widgets

	private static Adw.SwitchRow CreateSwitchRow (string title, bool active, Action<bool> onChanged)
	{
		Adw.SwitchRow row = Adw.SwitchRow.New ();
		row.Title = title;
		row.Active = active;
		Adw.SwitchRow.ActivePropertyDefinition.Notify (row, (_, _) => onChanged (row.Active));
		return row;
	}

	private static Adw.ComboRow CreateChoiceRow (
		string title,
		string? subtitle,
		string[] choices,
		int selected,
		Action<int> onChanged)
	{
		Adw.ComboRow row = Adw.ComboRow.New ();
		row.Title = title;
		if (subtitle is not null)
			row.Subtitle = subtitle;
		row.Model = Gtk.StringList.New (choices);
		row.Selected = (uint) selected;

		Adw.ComboRow.SelectedPropertyDefinition.Notify (row, (_, _) => {
			if (row.Selected < choices.Length)
				onChanged ((int) row.Selected);
		});

		return row;
	}

	private static Gtk.Button CreateResetButton (Action onClicked)
	{
		Gtk.Button button = Gtk.Button.NewFromIconName (Resources.Icons.EditUndo);
		button.TooltipText = Translations.GetString ("Reset to default");
		button.Valign = Gtk.Align.Center;
		button.AddCssClass (AdwaitaStyles.Flat);
		button.OnClicked += (_, _) => onClicked ();
		return button;
	}

	private static Gdk.RGBA ToRgba (Cairo.Color color) => new () {
		Red = (float) color.R,
		Green = (float) color.G,
		Blue = (float) color.B,
		Alpha = 1,
	};

	#endregion
}
