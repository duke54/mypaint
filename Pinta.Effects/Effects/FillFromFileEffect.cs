using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

public sealed class FillFromFileEffect (IServiceProvider services) : ImageFillEffect (services)
{
	public override string Icon => Resources.Icons.EffectsFillFile;

	public override string Name => Translations.GetString ("Fill From File");

	/// <summary>
	/// The last chosen file. It is used again when the effect is repeated.
	/// </summary>
	private Gio.File? file;

	public override async Task<bool> Prepare (bool configure)
	{
		if (configure || file is null) {
			if (await ChooseFile () is not Gio.File chosen)
				return false;
			file = chosen;
		}

		try {
			Image = LoadImage (file);
			return true;
		} catch (GLib.GException e) {
			await Chrome.ShowMessageDialog (
				Chrome.MainWindow,
				Translations.GetString ("The image could not be opened"),
				e.Message);
			return false;
		}
	}

	private async Task<Gio.File?> ChooseFile ()
	{
		using Gtk.FileFilter filter = Gtk.FileFilter.New ();
		filter.Name = Translations.GetString ("Image files");
		filter.AddPixbufFormats ();

		using Gio.ListStore filters = Gio.ListStore.New (Gtk.FileFilter.GetGType ());
		filters.Append (filter);

		using Gtk.FileDialog dialog = Gtk.FileDialog.New ();
		dialog.SetTitle (Translations.GetString ("Open Image File"));
		dialog.SetFilters (filters);
		if (file is not null)
			dialog.SetInitialFile (file);

		return await dialog.OpenFileAsync (Chrome.MainWindow);
	}

	private static ImageSurface LoadImage (Gio.File file)
	{
		using Gio.FileInputStream stream = file.Read (null);
		try {
			using GdkPixbuf.Pixbuf pixbuf = GdkPixbuf.Pixbuf.NewFromStream (stream, cancellable: null)!; // NRT: only nullable when an error is thrown
			ImageSurface result = CairoExtensions.CreateImageSurface (Format.Argb32, pixbuf.Width, pixbuf.Height);
			using Context g = new (result);
			g.DrawPixbuf (pixbuf, PointD.Zero);
			return result;
		} finally {
			stream.Close (null);
		}
	}
}
