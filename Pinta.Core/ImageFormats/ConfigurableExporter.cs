using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading;
using Cairo;

namespace Pinta.Core;

/// <param name="Data">The complete content of the file</param>
/// <param name="Preview">
/// The pixels that are contained in the file, with premultiplied alpha. They can be different from the pixels of the image.
/// </param>
public sealed record EncodedImage (byte[] Data, ColorBgra[] Preview);

/// <summary>
/// Saves images without layers in a format that has options.
/// </summary>
public abstract class ConfigurableExporter : IImageExporter
{
	/// <summary>
	/// Identifies the format in the settings file.
	/// </summary>
	public abstract string Id { get; }

	public abstract ImmutableArray<SaveOption> Options { get; }

	/// <summary>
	/// Creates the content of a file. This can be called from any thread.
	/// </summary>
	public abstract EncodedImage Encode (ImageSurface image, SaveOptions options, CancellationToken cancellation = default);

	public SaveOptions CreateDefaultOptions ()
		=> new (Id, Options.ToImmutableDictionary (option => option.Id, option => option.Default));

	/// <returns>
	/// The options that were chosen for the document, or otherwise the last chosen options for this format.
	/// </returns>
	public SaveOptions GetOptions (Document document, ISettingsService settings)
		=> document.SaveOptions?.FormatId == Id ? document.SaveOptions : LoadOptions (settings);

	/// <summary>
	/// Loads the options that were used for the last file with this format.
	/// </summary>
	public SaveOptions LoadOptions (ISettingsService settings)
	{
		SaveOptions result = CreateDefaultOptions ();

		foreach (SaveOption option in Options) {

			int value = settings.GetSetting (SettingNames.SaveOption (Id, option.Id), option.Default);

			if (option.IsValid (value))
				result = result.With (option.Id, value);
		}

		return result;
	}

	public void StoreOptions (ISettingsService settings, SaveOptions options)
	{
		foreach (SaveOption option in Options)
			settings.PutSetting (SettingNames.SaveOption (Id, option.Id), options[option.Id]);
	}

	/// <summary>
	/// Saves the document without asking for the options.
	/// </summary>
	public void Export (Document document, Gio.File file, Gtk.Window parent)
	{
		using ImageSurface image = document.GetFlattenedImage ();
		WriteFile (file, Encode (image, GetOptions (document, PintaCore.Settings)).Data, document.Resolution);
	}

	/// <param name="resolution">This is added to the file if the format supports it.</param>
	public static void WriteFile (Gio.File file, byte[] data, ImageResolution resolution)
	{
		data = ImageFileResolution.Write (data, resolution);

		using Stream stream = new GioStream (file.Replace ());
		stream.Write (data);
	}
}
