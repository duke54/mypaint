using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;
using Pinta.Gui.Widgets;

namespace Pinta;

/// <summary>
/// Allows the user to choose the options for a file format, and shows their effect on the image and on the size of the file.
/// </summary>
internal sealed class SaveOptionsDialog : Gtk.Dialog
{
	private const int SPACING = 6;
	private const int SETTINGS_WIDTH = 280;

	/// <summary>
	/// A slider changes its value many times until it reaches the desired value.
	/// </summary>
	private const int DELAY_MILLISECONDS = 100;

	private readonly ConfigurableExporter exporter;
	private readonly ImageSurface image;
	private readonly SaveOptionsPreview preview;
	private readonly Gtk.Label preview_header;
	private readonly Gtk.Box settings_box;

	/// <summary>
	/// Update the controls with the current options.
	/// </summary>
	private readonly List<Action> control_updates = [];

	private CancellationTokenSource? cancellation;
	private Task encoding_task = Task.CompletedTask;

	/// <summary>
	/// Belongs to the current options. This is null while the image is encoded, and after errors.
	/// </summary>
	private EncodedImage? encoded_image;

	/// <param name="image">The flattened image</param>
	/// <param name="initialOptions">The options that are shown at first</param>
	public SaveOptionsDialog (
		Gtk.Window parent,
		string formatName,
		ConfigurableExporter exporter,
		ImageSurface image,
		SaveOptions initialOptions,
		double checkerboardBrightness)
	{
		this.exporter = exporter;
		this.image = image;
		Options = initialOptions;

		// --- Settings

		settings_box = Gtk.Box.New (Gtk.Orientation.Vertical, 3 * SPACING);

		foreach (SaveOption option in exporter.Options)
			settings_box.Append (CreateControls (option));

		Gtk.ScrolledWindow scrolledSettings = Gtk.ScrolledWindow.New ();
		scrolledSettings.HscrollbarPolicy = Gtk.PolicyType.Never;
		scrolledSettings.Vexpand = true;
		scrolledSettings.Child = settings_box;

		Gtk.Button defaultsButton = Gtk.Button.NewWithMnemonic (Translations.GetString ("De_faults"));
		defaultsButton.Halign = Gtk.Align.Start;
		defaultsButton.OnClicked += (_, _) => SetOptions (exporter.CreateDefaultOptions ());

		Gtk.Box leftSide = Gtk.Box.New (Gtk.Orientation.Vertical, 2 * SPACING);
		leftSide.WidthRequest = SETTINGS_WIDTH;
		leftSide.Hexpand = false; // The sliders would use half of the window otherwise.
		leftSide.Append (scrolledSettings);
		leftSide.Append (defaultsButton);

		// --- Preview

		preview_header = Gtk.Label.New (string.Empty);
		preview_header.Halign = Gtk.Align.Start;
		preview_header.Wrap = true;
		preview_header.AddCssClass (AdwaitaStyles.Heading);

		preview = new SaveOptionsPreview (image.GetSize (), checkerboardBrightness) {
			TooltipText = Translations.GetString ("Scroll to zoom, drag to move the image."),
		};
		preview.Show (image.GetReadOnlyPixelData ());

		Gtk.Frame previewFrame = Gtk.Frame.New (null);
		previewFrame.Child = preview;

		Gtk.Box rightSide = Gtk.Box.New (Gtk.Orientation.Vertical, SPACING);
		rightSide.Append (preview_header);
		rightSide.Append (previewFrame);

		// --- Initialization (Gtk.Window)

		// Translators: {0} is the name of a file format, for example PNG
		Title = Translations.GetString ("Save Options ({0})", formatName);
		TransientFor = parent;
		Modal = true;
		DefaultWidth = 900;
		DefaultHeight = 560;

		// --- Initialization (Gtk.Dialog)

		this.AddCancelOkButtons ();
		this.SetDefaultResponse (Gtk.ResponseType.Ok);

		Gtk.Box contentArea = this.GetContentAreaBox ();
		contentArea.SetAllMargins (12);
		contentArea.SetOrientation (Gtk.Orientation.Horizontal);
		contentArea.Spacing = 3 * SPACING;
		contentArea.Append (leftSide);
		contentArea.Append (rightSide);

		SetOptions (initialOptions);

		// Otherwise the Enter key opens the list of the first option instead of saving the file.
		GetWidgetForResponse ((int) Gtk.ResponseType.Ok)!.GrabFocus ();
	}

	public SaveOptions Options { get; private set; }

	/// <returns>null if the user has cancelled the dialog.</returns>
	public async Task<EncodedImage?> ChooseOptions ()
	{
		try {
			while (await this.RunAsync () == Gtk.ResponseType.Ok) {

				// The image is possibly not encoded completely.
				Sensitive = false;
				await encoding_task;

				if (encoded_image is not null)
					return encoded_image;

				Sensitive = true;
			}

			return null;

		} finally {
			// The image must not be released while it is still in use.
			cancellation?.Cancel ();
			await encoding_task;
			preview.DisposeImage ();
			Destroy ();
		}
	}

	#region Settings

	private Gtk.Widget CreateControls (SaveOption option)
	{
		Gtk.Box result = Gtk.Box.New (Gtk.Orientation.Vertical, SPACING);
		result.Append (CreateControl (option));

		if (option.Description is not null) {
			Gtk.Label description = Gtk.Label.New (option.Description);
			description.AddCssClass (AdwaitaStyles.DimLabel);
			description.Halign = Gtk.Align.Start;
			description.Xalign = 0;
			description.Wrap = true;
			description.MaxWidthChars = 30;
			result.Append (description);
		}

		control_updates.Add (() => result.Sensitive = option.IsRelevant (Options));

		return result;
	}

	private Gtk.Widget CreateControl (SaveOption option)
	{
		switch (option.Kind) {

			case SaveOptionKind.Number:

				HScaleSpinButtonWidget slider = new (option.Default) {
					Label = option.Label,
					MinimumValue = option.Minimum,
					MaximumValue = option.Maximum,
				};
				slider.ValueChanged += (_, _) => ChangeOption (option, slider.ValueAsInt);

				// The slider sets its own initial value before it becomes visible.
				slider.OnRealize += (_, _) => slider.Value = Options[option.Id];
				control_updates.Add (() => slider.Value = Options[option.Id]);

				return slider;

			case SaveOptionKind.Choice:

				ComboBoxWidget comboBox = new (option.Choices) { Label = option.Label };
				comboBox.Changed += (_, _) => ChangeOption (option, comboBox.Active);
				control_updates.Add (() => comboBox.Active = Options[option.Id]);

				return comboBox;

			case SaveOptionKind.Switch:

				Gtk.CheckButton checkButton = Gtk.CheckButton.NewWithLabel (option.Label);
				checkButton.OnToggled += (_, _) => ChangeOption (option, checkButton.Active ? 1 : 0);
				control_updates.Add (() => checkButton.Active = Options.IsOn (option.Id));

				return checkButton;

			default:
				throw new ArgumentOutOfRangeException (nameof (option));
		}
	}

	private void ChangeOption (SaveOption option, int value)
	{
		if (Options[option.Id] != value)
			SetOptions (Options.With (option.Id, value));
	}

	private void SetOptions (SaveOptions options)
	{
		Options = options;

		foreach (Action update in control_updates)
			update ();

		StartEncoding ();
	}

	#endregion

	#region Preview

	private void StartEncoding ()
	{
		cancellation?.Cancel ();
		cancellation = new CancellationTokenSource ();
		encoded_image = null;
		ShowFileSize (Translations.GetString ("(computing)"));
		encoding_task = Encode (encoding_task, Options, cancellation.Token);
	}

	/// <summary>
	/// Encodes the image in the background, after the previous task has ended.
	/// </summary>
	private async Task Encode (Task previousTask, SaveOptions options, CancellationToken cancellationToken)
	{
		try {
			await previousTask;
			await Task.Delay (DELAY_MILLISECONDS, cancellationToken);

			EncodedImage result = await Task.Run (() => exporter.Encode (image, options, cancellationToken), cancellationToken);
			cancellationToken.ThrowIfCancellationRequested ();

			encoded_image = result;
			preview.Show (result.Preview);
			ShowFileSize (GLib.Functions.FormatSize ((ulong) result.Data.Length));

		} catch (OperationCanceledException) {
			// There are newer options, or the dialog was closed.
		} catch (UnsuitableImageException e) {
			preview_header.SetText (e.Message);
			preview_header.TooltipText = null;
			preview.Show (image.GetReadOnlyPixelData ());
		} catch (Exception e) {
			ShowFileSize (Translations.GetString ("(error)"));
			preview_header.TooltipText = e.Message;
			Console.Error.WriteLine ($"The image could not be encoded: {e}");
		}
	}

	private void ShowFileSize (string size)
	{
		// Translators: {0} is the size of the file, for example 1.2 MB
		preview_header.SetText (Translations.GetString ("Preview, file size: {0}", size));
		preview_header.TooltipText = null;
	}

	#endregion
}
