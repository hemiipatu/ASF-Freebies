using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ArchiSteamFarm.Core;
using ArchiSteamFarm.Helpers.Json;
using ASFFreebiesPlugin.Core;

namespace ASFFreebiesPlugin;

/// <summary>Keeps the rules and what has been claimed in the plugin's "data" folder.</summary>
internal static class Storage {
	internal const string FolderName = "data";

	private const string SettingsFile = "settings.json";
	private const string StateFile = "state.json";

	private static readonly Dictionary<string, string> Written = new(StringComparer.Ordinal);

	/// <summary>Where data is kept, or null when no folder could be written (everything then lasts until ASF stops).</summary>
	internal static string? Folder { get; private set; }

	internal static (SavedSettings Settings, SavedState State) Open(string pluginDirectory) {
		// Prefer the plugin folder; fall back to %LOCALAPPDATA% when ASF can't write there (e.g. under Program Files)
		string[] candidates = [
			Path.Join(pluginDirectory, FolderName),
			Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), nameof(ASFFreebiesPlugin), FolderName)
		];

		foreach (string candidate in candidates) {
			if (IsWritable(candidate)) {
				Folder = candidate;

				break;
			}
		}

		if (Folder == null) {
			ASF.ArchiLogger.LogGenericWarning($"{nameof(FreebiesPlugin)}: no writable folder, so rules and history are lost when ASF stops");
		} else {
			ASF.ArchiLogger.LogGenericInfo($"{nameof(FreebiesPlugin)}: data is kept in {Folder}");
		}

		return (Load<SavedSettings>(SettingsFile), Load<SavedState>(StateFile));
	}

	internal static void Save(SavedSettings settings) => Write(SettingsFile, settings.ToJsonText(true));
	internal static void Save(SavedState state) => Write(StateFile, state.ToJsonText());

	private static T Load<T>(string file) where T : class, new() {
		if (Folder == null) {
			return new T();
		}

		string path = Path.Join(Folder, file);

		if (!File.Exists(path)) {
			return new T();
		}

		try {
			return File.ReadAllText(path).ToJsonObject<T>() ?? new T();
		} catch (Exception e) {
			// Keep the unreadable file for the user instead of overwriting it at the next save
			string backup = path + ".bad";
			ASF.ArchiLogger.LogGenericWarning($"{nameof(FreebiesPlugin)}: couldn't read {path}, starting fresh and keeping it as {backup}: {e.Message}");

			try {
				File.Move(path, backup, true);
			} catch (Exception moveError) {
				ASF.ArchiLogger.LogGenericWarning($"{nameof(FreebiesPlugin)}: couldn't rename {path}: {moveError.Message}");
			}

			return new T();
		}
	}

	private static void Write(string file, string text) {
		if (Folder == null) {
			return;
		}

		lock (Written) {
			// Already on disk exactly like this
			if (Written.TryGetValue(file, out string? last) && string.Equals(last, text, StringComparison.Ordinal)) {
				return;
			}

			string path = Path.Join(Folder, file);
			string temp = path + ".tmp";

			try {
				// File.WriteAllText is trimmed out of ASF's OS builds, so write through a FileStream
				byte[] bytes = Encoding.UTF8.GetBytes(text);

				using (FileStream stream = new(temp, FileMode.Create, FileAccess.Write, FileShare.None)) {
					stream.Write(bytes, 0, bytes.Length);
					stream.Flush(true);
				}

				File.Move(temp, path, true);
				Written[file] = text;
			} catch (Exception e) {
				Written.Remove(file);
				ASF.ArchiLogger.LogGenericWarning($"{nameof(FreebiesPlugin)}: couldn't save {path}: {e.Message}");
			}
		}
	}

	private static bool IsWritable(string directory) {
		try {
			Directory.CreateDirectory(directory);
			string probe = Path.Join(directory, ".write-test");

			using (FileStream stream = new(probe, FileMode.Create, FileAccess.Write, FileShare.None)) {
				stream.WriteByte(0);
			}

			File.Delete(probe);

			return true;
		} catch (Exception) {
			return false;
		}
	}
}
