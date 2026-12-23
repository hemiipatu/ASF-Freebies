using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using SteamKit2;

namespace ASFFreebiesPlugin.Core;

/// <summary>A collection in a Steam library.</summary>
/// <param name="Dynamic">Fills itself from filters instead of a list of games.</param>
/// <param name="Json">The collection exactly as Steam gave it.</param>
/// <param name="Timestamp">When it was last changed (unix seconds).</param>
/// <param name="Damaged">Its timestamp isn't a fixed32, as version 7.1.0.1 of this plugin wrote it. The Steam app can't read the library while one is there.</param>
internal sealed record SteamCollection(string Key, string ID, string Name, int Games, bool Dynamic, string Json, ulong Timestamp, bool Damaged);

/// <summary>An account's collections, and the version of its library settings they were read from.</summary>
internal sealed record SteamLibrary(List<SteamCollection> Collections, ulong Version, int Entries, int Unreadable);

/// <summary>
///     Library collections as Steam keeps them for an account: entries of CloudConfigStore's namespace 1 whose key starts
///     with "user-collections.", with the collection as JSON. Valve doesn't document any of this.
/// </summary>
internal static class Collections {
	internal const string DownloadMethod = "CloudConfigStore.Download#1";
	internal const string UploadMethod = "CloudConfigStore.Upload#1";

	private const int LibraryNamespace = 1;
	private const int MaxTries = 3;
	private const string KeyPrefix = "user-collections.";

	/// <summary>Sends a request to a Steam service and returns its answer.</summary>
	internal delegate Task<(EResult Result, byte[] Body)> Caller(string method, byte[] body);

	/// <summary>Reads an account's collections; the library is null when Steam refused.</summary>
	internal static async Task<(EResult Result, SteamLibrary? Library)> Load(Caller call) {
		(EResult result, byte[] body) = await call(DownloadMethod, BuildDownload()).ConfigureAwait(false);

		return result == EResult.OK ? (result, Read(body)) : (result, null);
	}

	/// <summary>
	///     Adds a game to the collection with this name, which is created when there is none. Nothing else in the library changes.
	///     Returns why it failed, or null when the game is in the collection.
	/// </summary>
	/// <param name="keepCopy">Keeps a copy of an existing collection before it's changed; false stops the change.</param>
	internal static async Task<string?> Add(Caller call, string name, uint appID, Func<SteamCollection, bool> keepCopy) {
		for (int attempt = 1; attempt <= MaxTries; attempt++) {
			(EResult loaded, SteamLibrary? library) = await Load(call).ConfigureAwait(false);

			if (library == null) {
				return $"Steam didn't give the collections ({loaded})";
			}

			if (library.Collections.Any(static collection => collection.Damaged)) {
				return "the library has damaged entries; send freerepair first";
			}

			SteamCollection? existing = Find(library, name);

			if (existing is { Dynamic: true }) {
				return $"{existing.Name} is a dynamic collection, which Steam fills itself";
			}

			string? json = existing != null ? WithGame(existing.Json, appID) : null;

			if (existing != null) {
				if (json == null) {
					return $"{existing.Name} has a form the plugin doesn't know, so it was left alone";
				}

				if (json == existing.Json) {
					return null; // already in it
				}

				if (!keepCopy(existing)) {
					return $"no copy of {existing.Name} could be kept, so it was left alone";
				}
			}

			string id = existing?.ID ?? "uc-" + Guid.NewGuid().ToString("N")[..12];
			string key = existing?.Key ?? KeyPrefix + id;

			// Steam refuses the save when the library changed after the version it was read from
			(EResult saved, _) = await call(UploadMethod, BuildUpload(library.Version, [(key, json ?? NewCollection(id, name, appID), TimestampAfter(existing?.Timestamp ?? 0))])).ConfigureAwait(false);

			switch (saved) {
				case EResult.OK:
					(_, SteamLibrary? after) = await Load(call).ConfigureAwait(false);

					return after?.Collections.Any(collection => (collection.Key == key) && !collection.Damaged && Contains(collection.Json, appID)) == true ? null : $"Steam accepted {name}, but the game isn't in it";
				case EResult.RemoteFileConflict:
					continue; // read it again
				default:
					return $"Steam didn't save {name} ({saved})";
			}
		}

		return "the library kept changing at the same time";
	}

	/// <summary>Saves damaged collections again with the same content. Returns how many there were, and why it failed or null.</summary>
	internal static async Task<(int Damaged, string? Error)> Repair(Caller call) {
		int found = 0;

		for (int attempt = 1; attempt <= MaxTries; attempt++) {
			(EResult loaded, SteamLibrary? library) = await Load(call).ConfigureAwait(false);

			if (library == null) {
				return (found, $"Steam didn't give the collections ({loaded})");
			}

			List<(string Key, string Value, uint Timestamp)> entries = [.. library.Collections.Where(static collection => collection.Damaged).Select(static collection => (collection.Key, collection.Json, TimestampAfter(collection.Timestamp)))];

			if (entries.Count == 0) {
				return (found, null);
			}

			found = Math.Max(found, entries.Count);
			(EResult saved, _) = await call(UploadMethod, BuildUpload(library.Version, entries)).ConfigureAwait(false);

			switch (saved) {
				case EResult.OK:
					(_, SteamLibrary? after) = await Load(call).ConfigureAwait(false);

					return (found, after?.Collections.Any(static collection => collection.Damaged) == false ? null : "Steam accepted the repair, but the entries are still damaged");
				case EResult.RemoteFileConflict:
					continue; // read it again
				default:
					return (found, $"Steam didn't save the repair ({saved})");
			}
		}

		return (found, "the library kept changing at the same time");
	}

	private static uint TimestampAfter(ulong previous) => (uint) Math.Min(Math.Max((ulong) DateTimeOffset.UtcNow.ToUnixTimeSeconds(), previous + 1), uint.MaxValue);

	/// <summary>The user's collection with this name. Steam's own ones, such as favourites and hidden games, are never matched.</summary>
	private static SteamCollection? Find(SteamLibrary library, string name) =>
		library.Collections.FirstOrDefault(
			collection => (collection.ID.StartsWith("uc-", StringComparison.Ordinal) || collection.ID.StartsWith("from-tag-", StringComparison.Ordinal)) && string.Equals(collection.Name.Trim(), name, StringComparison.OrdinalIgnoreCase)
		);

	/// <summary>The collection with the game added and everything else kept, or null when it isn't in the known form.</summary>
	private static string? WithGame(string json, uint appID) {
		if (Contains(json, appID)) {
			return json;
		}

		using JsonDocument document = JsonDocument.Parse(json);
		JsonElement root = document.RootElement;

		if (!StoreItems.TryGet(root, "added", out JsonElement added) || (added.ValueKind != JsonValueKind.Array)) {
			return null;
		}

		using MemoryStream stream = new();

		using (Utf8JsonWriter writer = new(stream)) {
			writer.WriteStartObject();

			foreach (JsonProperty property in root.EnumerateObject()) {
				writer.WritePropertyName(property.Name);

				if (property.Name != "added") {
					property.Value.WriteTo(writer);

					continue;
				}

				writer.WriteStartArray();

				foreach (JsonElement game in added.EnumerateArray()) {
					game.WriteTo(writer);
				}

				writer.WriteNumberValue((long) appID);
				writer.WriteEndArray();
			}

			writer.WriteEndObject();
		}

		return Encoding.UTF8.GetString(stream.ToArray());
	}

	private static bool Contains(string json, uint appID) {
		using JsonDocument document = JsonDocument.Parse(json);

		if (!StoreItems.TryGet(document.RootElement, "added", out JsonElement added) || (added.ValueKind != JsonValueKind.Array)) {
			return false;
		}

		foreach (JsonElement game in added.EnumerateArray()) {
			if ((game.ValueKind == JsonValueKind.Number) && game.TryGetUInt32(out uint id) && (id == appID)) {
				return true;
			}
		}

		return false;
	}

	private static string NewCollection(string id, string name, uint appID) {
		using MemoryStream stream = new();

		using (Utf8JsonWriter writer = new(stream)) {
			writer.WriteStartObject();
			writer.WriteString("id", id);
			writer.WriteString("name", name);
			writer.WriteStartArray("added");
			writer.WriteNumberValue((long) appID);
			writer.WriteEndArray();
			writer.WriteStartArray("removed");
			writer.WriteEndArray();
			writer.WriteEndObject();
		}

		return Encoding.UTF8.GetString(stream.ToArray());
	}

	/// <summary>CCloudConfigStore_Download_Request for everything in the library's namespace.</summary>
	internal static byte[] BuildDownload() {
		using MemoryStream version = new();
		Wire.WriteNumber(version, 1, LibraryNamespace);
		Wire.WriteNumber(version, 2, 0);

		using MemoryStream request = new();
		Wire.WriteBytes(request, 1, version.ToArray());

		return request.ToArray();
	}

	/// <summary>CCloudConfigStore_Upload_Request with the entries to change; entries that aren't sent stay as they are.</summary>
	private static byte[] BuildUpload(ulong version, List<(string Key, string Value, uint Timestamp)> entries) {
		using MemoryStream space = new();
		Wire.WriteNumber(space, 1, LibraryNamespace);
		Wire.WriteNumber(space, 2, version);

		foreach ((string key, string value, uint timestamp) in entries) {
			using MemoryStream entry = new();
			Wire.WriteBytes(entry, 1, Encoding.UTF8.GetBytes(key));
			Wire.WriteBytes(entry, 3, Encoding.UTF8.GetBytes(value));

			// A fixed32: Steam's servers keep any other form too, but its app then can't read the library at all
			Wire.WriteFixed32(entry, 4, timestamp);
			Wire.WriteBytes(space, 3, entry.ToArray());
		}

		using MemoryStream request = new();
		Wire.WriteBytes(request, 1, space.ToArray());

		return request.ToArray();
	}

	/// <summary>Reads a CCloudConfigStore_Download_Response.</summary>
	internal static SteamLibrary Read(byte[] body) {
		List<SteamCollection> collections = [];
		ulong version = 0;
		int entries = 0;
		int unreadable = 0;

		foreach (Wire.Field space in Wire.Read(body, 0, body.Length)) {
			if ((space.Number != 1) || (space.Data == null)) {
				continue;
			}

			foreach (Wire.Field entry in Wire.Read(space.Data, 0, space.Data.Length)) {
				if (entry.Number == 2) {
					version = entry.Value;
				}

				if ((entry.Number != 3) || (entry.Data == null)) {
					continue;
				}

				entries++;
				string key = "";
				string value = "";
				ulong timestamp = 0;
				bool deleted = false;
				bool damaged = false;

				foreach (Wire.Field field in Wire.Read(entry.Data, 0, entry.Data.Length)) {
					switch (field.Number) {
						case 1:
							key = field.Text;

							break;
						case 2:
							deleted = field.Value != 0;

							break;
						case 3:
							value = field.Text;

							break;
						case 4:
							timestamp = field.Value;
							damaged |= field.Type != Wire.Fixed32;

							break;
					}
				}

				if (deleted || (value.Length == 0) || !key.StartsWith(KeyPrefix, StringComparison.Ordinal)) {
					continue;
				}

				SteamCollection? collection = ReadCollection(key, value, timestamp, damaged);

				if (collection != null) {
					collections.Add(collection);
				} else {
					unreadable++;
				}
			}
		}

		return new SteamLibrary(collections, version, entries, unreadable);
	}

	private static SteamCollection? ReadCollection(string key, string json, ulong timestamp, bool damaged) {
		try {
			using JsonDocument document = JsonDocument.Parse(json);
			JsonElement root = document.RootElement;
			string id = StoreItems.Text(root, "id");

			if (id.Length == 0) {
				return null;
			}

			int games = StoreItems.TryGet(root, "added", out JsonElement added) && (added.ValueKind == JsonValueKind.Array) ? added.GetArrayLength() : 0;
			bool dynamic = StoreItems.TryGet(root, "filterSpec", out JsonElement filter) && (filter.ValueKind == JsonValueKind.Object);

			return new SteamCollection(key, id, StoreItems.Text(root, "name"), games, dynamic, json, timestamp, damaged);
		} catch (JsonException) {
			return null;
		}
	}
}
