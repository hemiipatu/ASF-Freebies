using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using ArchiSteamFarm.Core;
using ArchiSteamFarm.Steam;
using ArchiSteamFarm.Steam.Integration;
using ArchiSteamFarm.Web.Responses;
using ASFFreebiesPlugin.Core;
using SteamKit2;

namespace ASFFreebiesPlugin;

/// <summary>Everything done with a bot's account: what it owns, claiming, and messages to the owner.</summary>
internal static class Accounts {
	/// <summary>What the account owns and ignores, from the store's own data for the signed-in user. Null when Steam didn't answer.</summary>
	internal static async Task<AccountData?> Load(Bot bot) {
		// The number only keeps caches from answering with an older list
		Uri request = new(ArchiWebHandler.SteamStoreURL, "/dynamicstore/userdata/?t=" + DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
		ObjectResponse<JsonElement>? response = await bot.ArchiWebHandler.UrlGetToJsonObjectWithSession<JsonElement>(request).ConfigureAwait(false);

		if (response == null) {
			return null;
		}

		AccountData? data = Read(response.Content);

		if (data == null) {
			return null;
		}

		foreach (uint subID in bot.OwnedPackages.Keys) {
			data.OwnedSubs.Add(subID);
		}

		return data;
	}

	internal static AccountData? Read(JsonElement root) {
		if (!StoreItems.TryGet(root, "rgOwnedApps", out JsonElement ownedApps) || !StoreItems.TryGet(root, "rgOwnedPackages", out JsonElement ownedSubs)) {
			return null;
		}

		AccountData data = new() { OwnedApps = IDs(ownedApps), OwnedSubs = IDs(ownedSubs) };

		// Signed-out answers have empty lists; claiming on those would ask Steam for everything the account already has
		if ((data.OwnedApps.Count == 0) && (data.OwnedSubs.Count == 0)) {
			return null;
		}

		// { "appid": reason }, but [] when nothing is ignored
		if (StoreItems.TryGet(root, "rgIgnoredApps", out JsonElement ignored) && (ignored.ValueKind == JsonValueKind.Object)) {
			foreach (JsonProperty entry in ignored.EnumerateObject()) {
				if (uint.TryParse(entry.Name, NumberStyles.None, CultureInfo.InvariantCulture, out uint appID)) {
					data.IgnoredApps.Add(appID);
				}
			}
		}

		if (StoreItems.TryGet(root, "rgExcludedTags", out JsonElement tags) && (tags.ValueKind == JsonValueKind.Array)) {
			foreach (JsonElement tag in tags.EnumerateArray()) {
				data.IgnoredTags.Add((uint) StoreItems.Number(tag, "tagid"));
			}
		}

		if (StoreItems.TryGet(root, "rgExcludedContentDescriptorIDs", out JsonElement descriptors)) {
			foreach (uint id in IDs(descriptors)) {
				data.IgnoredDescriptors.Add(id);
			}
		}

		return data;
	}

	internal static async Task<(ClaimOutcome Outcome, string Detail)> Claim(Bot bot, Offer offer) {
		if (offer.Kind == OfferKind.Playtest) {
			return await JoinPlaytest(bot, offer).ConfigureAwait(false);
		}

		if (offer.SubID != 0) {
			(EResult result, EPurchaseResultDetail detail) = await bot.Actions.AddFreeLicensePackage(offer.SubID).ConfigureAwait(false);

			return Answers.ForSub(result, detail);
		}

		(EResult appResult, IReadOnlyCollection<uint>? apps, IReadOnlyCollection<uint>? packages) = await bot.Actions.AddFreeLicenseApp(offer.AppID).ConfigureAwait(false);

		return Answers.ForApp(appResult, apps?.Count ?? 0, packages?.Count ?? 0);
	}

	/// <summary>
	///     Adds a game to the collection the rules name, and to the second one when it has achievements. Returns what happened,
	///     for the user.
	/// </summary>
	internal static async Task<string> Collect(Bot bot, uint appID, ClaimRules rules, string country) {
		List<string> added = [];
		List<string> problems = [];
		await AddTo(rules.CollectionName).ConfigureAwait(false);

		if ((rules.AchievementsCollection.Length > 0) && !string.Equals(rules.AchievementsCollection, rules.CollectionName, StringComparison.OrdinalIgnoreCase)) {
			bool? achievements = await Sources.HasAchievements(appID, country).ConfigureAwait(false);

			if (achievements == true) {
				await AddTo(rules.AchievementsCollection).ConfigureAwait(false);
			} else if (achievements == null) {
				problems.Add($"Not added to {rules.AchievementsCollection}: Steam's store doesn't say whether it has achievements");
			}
		}

		if (added.Count > 0) {
			problems.Insert(0, $"In the {(added.Count == 1 ? "collection" : "collections")} {string.Join(" and ", added)}");
		}

		return string.Join(". ", problems);

		async Task AddTo(string collection) {
			string? error = await AddToCollection(bot, appID, collection).ConfigureAwait(false);

			if (error == null) {
				added.Add(collection);
			} else {
				problems.Add($"Not added to {collection}: {error}");
			}
		}
	}

	/// <summary>Adds a game to a collection in the bot's Steam library. Returns why it failed, or null.</summary>
	private static async Task<string?> AddToCollection(Bot bot, uint appID, string collection) {
		SteamService? service = FreebiesPlugin.ServiceOf(bot);

		if (!bot.IsConnectedAndLoggedOn || (service == null)) {
			return "the bot is offline";
		}

		string? error;

		try {
			error = await Collections.Add(service.Call, collection, appID, existing => Storage.KeepCopy($"{bot.BotName}-{existing.ID}", existing.Json)).ConfigureAwait(false);
		} catch (Exception e) {
			bot.ArchiLogger.LogGenericException(e);
			error = e.Message;
		}

		bot.ArchiLogger.LogGenericInfo($"{nameof(FreebiesPlugin)}: app {appID.ToString(CultureInfo.InvariantCulture)}, collection {collection}: {error ?? "added"}");

		return error;
	}

	private static async Task<(ClaimOutcome Outcome, string Detail)> JoinPlaytest(Bot bot, Offer offer) {
		if (offer.BaseAppID == 0) {
			return (ClaimOutcome.Failed, "Steam doesn't say which game this playtest belongs to");
		}

		Uri request = new(ArchiWebHandler.SteamStoreURL, "/ajaxrequestplaytestaccess/" + offer.BaseAppID.ToString(CultureInfo.InvariantCulture));

		// Room for the session ID, which ASF adds
		Dictionary<string, string> data = new(1, StringComparer.Ordinal);
		ObjectResponse<JsonElement>? response = await bot.ArchiWebHandler.UrlPostToJsonObjectWithSession<JsonElement>(request, data: (IDictionary<string, string>) data, maxTries: 1).ConfigureAwait(false);

		if ((response == null) || (StoreItems.Number(response.Content, "success") != 1)) {
			return (ClaimOutcome.Failed, "The playtest isn't open");
		}

		// "granted" is null when places are limited and the account joined the waiting list
		bool granted = StoreItems.TryGet(response.Content, "granted", out JsonElement value) && (value.ValueKind != JsonValueKind.Null);

		return (ClaimOutcome.Claimed, granted ? "" : "Asked for a place; the developer decides");
	}

	/// <summary>Sends the owner (SteamOwnerID in ASF's config) a chat message. A bot can't write to itself, so another one steps in.</summary>
	internal static async Task Notify(Bot bot, string message) {
		ulong owner = ASF.GlobalConfig?.SteamOwnerID ?? 0;

		if (owner == 0) {
			return;
		}

		Bot? sender = bot.SteamID != owner ? bot : Bot.BotsReadOnly?.Values.FirstOrDefault(other => other.IsConnectedAndLoggedOn && (other.SteamID != owner));

		if (sender == null) {
			return;
		}

		try {
			await sender.SendMessage(owner, message).ConfigureAwait(false);
		} catch (Exception e) {
			sender.ArchiLogger.LogGenericWarning($"{nameof(FreebiesPlugin)}: couldn't send a message to the owner: {e.Message}");
		}
	}

	private static HashSet<uint> IDs(JsonElement values) {
		HashSet<uint> result = [];

		if (values.ValueKind == JsonValueKind.Array) {
			foreach (JsonElement value in values.EnumerateArray()) {
				if ((value.ValueKind == JsonValueKind.Number) && value.TryGetUInt32(out uint id)) {
					result.Add(id);
				}
			}
		}

		return result;
	}
}
