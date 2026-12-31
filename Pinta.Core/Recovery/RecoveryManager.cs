using System;
using System.Buffers;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Cairo;

namespace Pinta.Core;

/// <summary>
/// Regularly stores copies of all unsaved images, so that they can be restored after a crash or if the
/// battery is empty. The copies are deleted when an image is saved or closed.
/// </summary>
public sealed class RecoveryManager
{
	private const string DIRECTORY = "recovery";
	private const string LOCK_FILE = "lock";
	private const string EXTENSION = ".recovery";
	private const string TEMPORARY_EXTENSION = ".tmp";

	private const uint CHECK_INTERVAL = 15_000; // Milliseconds

	/// <summary>
	/// The minimum time between two copies of the same image.
	/// </summary>
	private static readonly TimeSpan copy_interval = TimeSpan.FromMinutes (1);

	/// <summary>
	/// For very large images, the copies are created less often.
	/// </summary>
	private const int MAXIMUM_LOAD_FACTOR = 20;

	private sealed class State
	{
		public required string Path { get; init; }

		/// <summary>
		/// Whether the image was changed since the last copy.
		/// </summary>
		public bool HasChanged { get; set; }

		public DateTime NextCopy { get; set; } = DateTime.MinValue;

		/// <summary>
		/// If the image was restored, this is the previous copy. It is kept until there is a new one.
		/// </summary>
		public string? PreviousPath { get; set; }
	}

	private readonly WorkspaceManager workspace;
	private readonly string root_directory;
	private readonly string session_directory;
	private readonly Dictionary<Document, State> states = [];

	private FileStream? session_lock;
	private bool is_copying;
	private uint timer_id;

	public RecoveryManager (WorkspaceManager workspace, string settingsDirectory)
	{
		this.workspace = workspace;
		root_directory = System.IO.Path.Combine (settingsDirectory, DIRECTORY);
		session_directory = System.IO.Path.Combine (root_directory, Guid.NewGuid ().ToString ("N"));

		workspace.DocumentActivated += (_, e) => AddDocument (e.Document);
		workspace.DocumentClosed += (_, e) => RemoveDocument (e.Document);
	}

	/// <summary>
	/// Starts to create copies.
	/// </summary>
	public void Start ()
	{
		try {
			Directory.CreateDirectory (session_directory);

			// The file stays locked until the end of the process, even if it crashes.
			session_lock = new FileStream (GetLockPath (session_directory), FileMode.Create, FileAccess.ReadWrite, FileShare.None);
		} catch (Exception e) when (IsFileError (e)) {
			Console.Error.WriteLine ($"No recovery copies can be stored: {e.Message}");
			return;
		}

		timer_id = GLib.Functions.TimeoutAdd (GLib.Constants.PRIORITY_DEFAULT_IDLE, CHECK_INTERVAL, () => {
			_ = CopyChangedDocuments ();
			return true;
		});
	}

	/// <summary>
	/// Deletes all copies of this session. This is called if the user closes the application.
	/// </summary>
	public void End ()
	{
		if (timer_id > 0) {
			GLib.Source.Remove (timer_id);
			timer_id = 0;
		}

		session_lock?.Dispose ();
		session_lock = null;

		TryDeleteDirectory (session_directory);
	}

	private void AddDocument (Document document)
	{
		State state = new () {
			Path = System.IO.Path.Combine (session_directory, Guid.NewGuid ().ToString ("N") + EXTENSION),
		};

		states.Add (document, state);

		document.History.HistoryItemAdded += (_, _) => state.HasChanged = true;
		document.History.ActionUndone += (_, _) => state.HasChanged = true;
		document.History.ActionRedone += (_, _) => state.HasChanged = true;

		// The copy isn't needed anymore after the image has been saved.
		document.IsDirtyChanged += (_, _) => {
			if (!document.IsDirty)
				DeleteCopies (state);
			else
				state.HasChanged = true;
		};
	}

	private void RemoveDocument (Document document)
	{
		if (states.Remove (document, out State? state))
			DeleteCopies (state);
	}

	private static void DeleteCopies (State state)
	{
		TryDeleteFile (state.Path);

		if (state.PreviousPath is null)
			return;

		TryDeleteFile (state.PreviousPath);
		TryDeleteEmptySession (System.IO.Path.GetDirectoryName (state.PreviousPath)!);
		state.PreviousPath = null;
	}

	/// <summary>
	/// Creates new copies of all images that were changed. The compression runs in the background.
	/// </summary>
	internal async Task CopyChangedDocuments ()
	{
		if (is_copying)
			return;

		is_copying = true;

		try {
			DateTime now = DateTime.UtcNow;

			foreach (var (document, state) in states.ToList ()) {

				if (!document.IsDirty || !state.HasChanged || now < state.NextCopy)
					continue;

				DateTime start = DateTime.UtcNow;
				state.HasChanged = false;

				if (!await TryCopyDocument (document, state.Path))
					state.HasChanged = true;

				TimeSpan duration = DateTime.UtcNow - start;
				TimeSpan interval = duration * MAXIMUM_LOAD_FACTOR;
				state.NextCopy = DateTime.UtcNow + (interval > copy_interval ? interval : copy_interval);

				// The image can be closed or saved while the copy is created.
				if (!states.ContainsKey (document) || !document.IsDirty) {
					DeleteCopies (state);
				} else if (!state.HasChanged && state.PreviousPath is not null) {
					string previousPath = state.PreviousPath;
					state.PreviousPath = null;
					TryDeleteFile (previousPath);
					TryDeleteEmptySession (System.IO.Path.GetDirectoryName (previousPath)!);
				}
			}
		} finally {
			is_copying = false;
		}
	}

	private async Task<bool> TryCopyDocument (Document document, string path)
	{
		string temporaryPath = path + TEMPORARY_EXTENSION;
		ImmutableArray<UserLayer> layers = [.. document.Layers.UserLayers];
		RecoveryInfo info = CreateInfo (document, layers);
		int length = RecoveryFile.GetLength (info);
		byte[] buffer = ArrayPool<byte>.Shared.Rent (length);

		try {
			using (RecoveryFile.Writer writer = new (temporaryPath, info)) {

				foreach (UserLayer layer in layers) {

					// The user can continue to work while the previous layer is compressed.
					bool isUnchanged =
						states.ContainsKey (document)
						&& document.ImageSize == new Size (info.Width, info.Height)
						&& document.Layers.UserLayers.SequenceEqual (layers);

					if (!isUnchanged)
						return false;

					CopyPixels (document, layer, buffer.AsSpan (0, length));
					await Task.Run (() => writer.AddLayer (buffer.AsSpan (0, length)));
				}

				await Task.Run (writer.Complete);
			}

			File.Move (temporaryPath, path, overwrite: true);
			return true;

		} catch (Exception e) when (IsFileError (e)) {
			Console.Error.WriteLine ($"Failed to store a recovery copy: {e.Message}");
			return false;
		} finally {
			ArrayPool<byte>.Shared.Return (buffer);
			TryDeleteFile (temporaryPath);
		}
	}

	private static RecoveryInfo CreateInfo (Document document, ImmutableArray<UserLayer> layers)
		=> new () {
			Name = document.DisplayName,
			FileUri = document.File?.GetUri (),
			FileType = document.FileType,
			Width = document.ImageSize.Width,
			Height = document.ImageSize.Height,
			Resolution = document.Resolution.Value,
			ResolutionUnit = document.Resolution.Unit,
			CurrentLayer = document.Layers.CurrentUserLayerIndex,
			Time = DateTime.UtcNow,
			Layers = [.. layers.Select (l => new RecoveryLayerInfo (l.Name, l.Opacity, l.Hidden, l.BlendMode, l.FindContent ()?.Content))],
		};

	/// <summary>
	/// Copies the content of a layer, including shapes that can still be edited and pixels that are being moved.
	/// </summary>
	private static void CopyPixels (Document document, UserLayer layer, Span<byte> destination)
	{
		List<Layer> parts = [.. layer.GetLayersToPaint ().Where (part => part != layer)];

		if (layer == document.Layers.CurrentUserLayer && document.Layers.ShowSelectionLayer)
			parts.Add (document.Layers.SelectionLayer);

		if (parts.Count == 0) {
			layer.Surface.Flush ();
			layer.Surface.GetData ()[..destination.Length].CopyTo (destination);
			return;
		}

		using ImageSurface combined = CairoExtensions.CreateImageSurface (Format.Argb32, layer.Surface.Width, layer.Surface.Height);

		using (Context g = new (combined)) {
			g.SetSourceSurface (layer.Surface, 0, 0);
			g.Paint ();

			foreach (Layer part in parts)
				part.Draw (g);
		}

		combined.Flush ();
		combined.GetData ()[..destination.Length].CopyTo (destination);
	}

	/// <summary>
	/// A copy from a session that didn't end normally.
	/// </summary>
	public sealed record AbandonedCopy (string Path, RecoveryInfo Info);

	/// <summary>
	/// Finds the copies of previous sessions that didn't end normally. Other running instances are ignored.
	/// </summary>
	public ImmutableArray<AbandonedCopy> FindAbandonedCopies ()
	{
		var result = ImmutableArray.CreateBuilder<AbandonedCopy> ();

		foreach (string directory in GetAbandonedSessions ()) {

			foreach (string path in Directory.EnumerateFiles (directory, "*" + EXTENSION)) {
				try {
					result.Add (new AbandonedCopy (path, RecoveryFile.ReadInfo (path)));
				} catch (Exception e) when (IsFileError (e)) {
					Console.Error.WriteLine ($"Invalid recovery copy: {e.Message}");
				}
			}

			TryDeleteEmptySession (directory);
		}

		result.Sort ((a, b) => a.Info.Time.CompareTo (b.Info.Time));
		return result.ToImmutable ();
	}

	private IEnumerable<string> GetAbandonedSessions ()
	{
		if (!Directory.Exists (root_directory))
			return [];

		try {
			return Directory.EnumerateDirectories (root_directory).Where (d => d != session_directory && !IsLocked (d)).ToList ();
		} catch (Exception e) when (IsFileError (e)) {
			return [];
		}
	}

	private static bool IsLocked (string directory)
	{
		string path = GetLockPath (directory);

		if (!File.Exists (path))
			return false;

		try {
			using FileStream _ = new (path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
			return false;
		} catch (Exception e) when (IsFileError (e)) {
			return true;
		}
	}

	/// <summary>
	/// Opens an image from a copy. The user still has to save it.
	/// </summary>
	public Document Restore (AbandonedCopy copy)
	{
		var (info, surfaces) = RecoveryFile.Read (copy.Path);

		Gio.File? file = info.FileUri is null || info.FileType is null ? null : Gio.FileHelper.NewForUri (info.FileUri);

		Document document = new (
			PintaCore.Actions,
			PintaCore.Tools,
			workspace,
			new Size (info.Width, info.Height),
			file,
			info.FileType) {
			Resolution = new ImageResolution (info.Resolution, info.ResolutionUnit),
		};

		if (file is null)
			document.DisplayName = info.Name;

		for (int i = 0; i < surfaces.Length; i++) {
			RecoveryLayerInfo layerInfo = info.Layers[i];
			UserLayer layer = document.Layers.CreateLayer (layerInfo.Name);
			layer.Surface = surfaces[i];
			layer.Opacity = layerInfo.Opacity;
			layer.Hidden = layerInfo.Hidden;
			layer.BlendMode = layerInfo.BlendMode;

			if (layerInfo.Content is not null)
				layer.AddContent (layerInfo.Content);

			document.Layers.Insert (layer, i);
		}

		document.Layers.SetCurrentUserLayer (info.CurrentLayer);

		workspace.ActivateDocument (document);

		document.History.PushNewItem (new BaseHistoryItem (Resources.Icons.FileOpen, Translations.GetString ("Restore Image")));
		document.History.SetDirty ();

		states[document].PreviousPath = copy.Path;

		return document;
	}

	/// <summary>
	/// Deletes copies that the user doesn't need.
	/// </summary>
	public static void Discard (IEnumerable<AbandonedCopy> copies)
	{
		foreach (AbandonedCopy copy in copies) {
			TryDeleteFile (copy.Path);
			TryDeleteEmptySession (System.IO.Path.GetDirectoryName (copy.Path)!);
		}
	}

	private static string GetLockPath (string directory)
		=> System.IO.Path.Combine (directory, LOCK_FILE);

	/// <summary>
	/// Deletes the directory of a session if it doesn't contain any copies.
	/// </summary>
	private static void TryDeleteEmptySession (string directory)
	{
		try {
			if (Directory.Exists (directory) && !Directory.EnumerateFiles (directory, "*" + EXTENSION).Any ())
				Directory.Delete (directory, recursive: true);
		} catch (Exception e) when (IsFileError (e)) {
			Console.Error.WriteLine (e.Message);
		}
	}

	private static void TryDeleteDirectory (string directory)
	{
		try {
			if (Directory.Exists (directory))
				Directory.Delete (directory, recursive: true);
		} catch (Exception e) when (IsFileError (e)) {
			Console.Error.WriteLine (e.Message);
		}
	}

	private static void TryDeleteFile (string path)
	{
		try {
			File.Delete (path);
		} catch (Exception e) when (IsFileError (e)) {
			Console.Error.WriteLine (e.Message);
		}
	}

	private static bool IsFileError (Exception e)
		=> e is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException;
}
