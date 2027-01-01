using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using ArchiSteamFarm.Core;
using ArchiSteamFarm.Helpers.Json;
using ASFFreebiesPlugin.Core;

namespace ASFFreebiesPlugin;

/// <summary>Keeps the rules and what has been claimed in the plugin's "data" folder.</summary>
internal static class Storage {
	internal const string FolderName = "data";

	private const string CopiesFolder = "collections";
	private const string SettingsFile = "settings.json";
	private const string StateFile = "state.json";

	private static readonly Dictionary<string, string> Written = new(StringComparer.Ordinal);

	/// <summary>Where data is kept, or null when no folder could be written (everything then lasts until ASF stops).</summary>
	internal static string? Folder { get; private set; }

	internal static (SavedSettings Settings, SavedState State) Open(string pluginDirectory) {
		Folder = Candidates(pluginDirectory, FolderName).FirstOrDefault(IsWritable);

		if (Folder == null) {
			ASF.ArchiLogger.LogGenericWarning($"{nameof(FreebiesPlugin)}: no writable folder, so rules and history are lost when ASF stops");
		} else {
			ASF.ArchiLogger.LogGenericInfo($"{nameof(FreebiesPlugin)}: data is kept in {Folder}");
		}

		return (Load<SavedSettings>(SettingsFile), Load<SavedState>(StateFile));
	}

	/// <summary>Where a folder of the plugin's can be: with the plugin, or in %LOCALAPPDATA% when ASF can't write there (e.g. under Program Files).</summary>
	internal static string[] Candidates(string pluginDirectory, string folder) => [
		Path.Join(pluginDirectory, folder),
		Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), nameof(ASFFreebiesPlugin), folder)
	];

	internal static void Save(SavedSettings settings) => Write(SettingsFile, settings.ToJsonText(true));
	internal static void Save(SavedState state) => Write(StateFile, state.ToJsonText());

	/// <summary>Keeps a day's first copy of something the plugin is about to change. False when it couldn't be written.</summary>
	internal static bool KeepCopy(string name, string text) {
		if (Folder == null) {
			return false;
		}

		StringBuilder safe = new();

		foreach (char letter in name) {
			safe.Append(char.IsLetterOrDigit(letter) || letter is '-' or '_' ? letter : '_');
		}

		string directory = Path.Join(Folder, CopiesFolder);
		string path = Path.Join(directory, $"{safe}-{DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.json");

		try {
			Directory.CreateDirectory(directory);

			if (!File.Exists(path)) {
				WriteFile(path, Encoding.UTF8.GetBytes(text));
			}

			return true;
		} catch (Exception e) when (IsFileError(e)) {
			ASF.ArchiLogger.LogGenericWarning($"{nameof(FreebiesPlugin)}: couldn't save {path}: {e.Message}");

			return false;
		}
	}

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
		} catch (Exception e) when (IsFileError(e) || e is JsonException or NotSupportedException) {
			// Keep the unreadable file for the user instead of overwriting it at the next save
			string backup = path + ".bad";
			ASF.ArchiLogger.LogGenericWarning($"{nameof(FreebiesPlugin)}: couldn't read {path}, starting fresh and keeping it as {backup}: {e.Message}");

			try {
				File.Move(path, backup, true);
			} catch (Exception moveError) when (IsFileError(moveError)) {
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
			try {
				WriteFile(path, Encoding.UTF8.GetBytes(text));
				Written[file] = text;
			} catch (Exception e) when (IsFileError(e)) {
				Written.Remove(file);
				ASF.ArchiLogger.LogGenericWarning($"{nameof(FreebiesPlugin)}: couldn't save {path}: {e.Message}");
			}
		}
	}

	/// <summary>True for what reading and writing files can run into: a full or missing disk, a file in use, no access.</summary>
	internal static bool IsFileError(Exception e) => e is IOException or UnauthorizedAccessException;

	/// <summary>Replaces a file in one step, so a crash never leaves half of one.</summary>
	internal static void WriteFile(string path, byte[] bytes) {
		// File.WriteAllText is trimmed out of ASF's OS builds, so write through a FileStream
		string temp = path + ".tmp";

		using (FileStream stream = new(temp, FileMode.Create, FileAccess.Write, FileShare.None)) {
			stream.Write(bytes, 0, bytes.Length);
			stream.Flush(true);
		}

		File.Move(temp, path, true);
	}

	/// <summary>Copies a folder with everything in it. A file already in the target was written later, so it stays.</summary>
	internal static void CopyMissing(string source, string target) {
		Directory.CreateDirectory(target);

		// With a pattern: the overload without one is trimmed out of ASF's build
		foreach (string file in Directory.GetFiles(source, "*")) {
			string copy = Path.Join(target, Path.GetFileName(file));

			if (!File.Exists(copy)) {
				File.Copy(file, copy);
			}
		}

		foreach (string folder in Directory.GetDirectories(source)) {
			CopyMissing(folder, Path.Join(target, Path.GetFileName(folder)));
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
		} catch (Exception e) when (IsFileError(e)) {
			return false;
		}
	}
}
