using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Pinta.Core;

namespace Pinta;

/// <summary>
/// Asks the user what to do with the images that were not saved before a crash.
/// </summary>
internal static class RecoveryDialog
{
	private const string LATER_RESPONSE = "later";
	private const string DISCARD_RESPONSE = "discard";
	private const string RESTORE_RESPONSE = "restore";

	private const int MAXIMUM_NAMES = 10;

	public static async Task Run (RecoveryManager recovery, ChromeManager chrome)
	{
		ImmutableArray<RecoveryManager.AbandonedCopy> copies = recovery.FindAbandonedCopies ();

		if (copies.IsEmpty)
			return;

		using Adw.MessageDialog dialog = Adw.MessageDialog.New (
			chrome.MainWindow,
			Translations.GetString ("Restore unsaved images?"),
			CreateText (copies));

		dialog.AddResponse (LATER_RESPONSE, Translations.GetString ("Ask _Later"));
		dialog.AddResponse (DISCARD_RESPONSE, Translations.GetString ("_Discard"));
		dialog.AddResponse (RESTORE_RESPONSE, Translations.GetString ("_Restore"));
		dialog.SetResponseAppearance (DISCARD_RESPONSE, Adw.ResponseAppearance.Destructive);
		dialog.SetResponseAppearance (RESTORE_RESPONSE, Adw.ResponseAppearance.Suggested);
		dialog.CloseResponse = LATER_RESPONSE;
		dialog.DefaultResponse = RESTORE_RESPONSE;

		switch (await dialog.RunAsync ()) {
			case DISCARD_RESPONSE:
				RecoveryManager.Discard (copies);
				break;
			case RESTORE_RESPONSE:
				await Restore (recovery, chrome, copies);
				break;
		}
	}

	private static string CreateText (ImmutableArray<RecoveryManager.AbandonedCopy> copies)
	{
		StringBuilder result = new ();
		result.AppendLine (Translations.GetString ("The application was not closed properly. Copies of these images are available:"));
		result.AppendLine ();

		foreach (var copy in copies.Take (MAXIMUM_NAMES))
			result.AppendLine ($"{copy.Info.Name} ({copy.Info.Time.ToLocalTime ():g})");

		if (copies.Length > MAXIMUM_NAMES)
			result.AppendLine ("…");

		return result.ToString ().TrimEnd ();
	}

	private static async Task Restore (RecoveryManager recovery, ChromeManager chrome, ImmutableArray<RecoveryManager.AbandonedCopy> copies)
	{
		foreach (var copy in copies) {
			try {
				recovery.Restore (copy);
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) {
				await chrome.ShowMessageDialog (
					chrome.MainWindow,
					Translations.GetString ("The image can't be restored"),
					$"{copy.Info.Name}: {e.Message}");
			}
		}
	}
}
