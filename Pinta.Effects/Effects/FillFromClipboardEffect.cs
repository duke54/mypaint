using System;
using System.Threading.Tasks;
using Pinta.Core;

namespace Pinta.Effects;

public sealed class FillFromClipboardEffect (IServiceProvider services) : ImageFillEffect (services)
{
	public override string Icon => Resources.Icons.EffectsFillClipboard;

	public override string Name => Translations.GetString ("Fill From Clipboard");

	public override async Task<bool> Prepare (bool configure)
	{
		Image = (await ReferenceImages.CreateAsync (Workspace)).Clipboard;
		if (Image is not null)
			return true;

		await Chrome.ShowMessageDialog (
			Chrome.MainWindow,
			Translations.GetString ("There is no image in the clipboard"),
			Translations.GetString ("Copy the image first that should be used for the filling."));

		return false;
	}
}
