using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ArchiSteamFarm.Core;
using ArchiSteamFarm.Web.Responses;
using ASFFreebiesPlugin.Core;

namespace ASFFreebiesPlugin;

/// <summary>Everything read from the web without an account.</summary>
internal static class Sources {
	private const int CommunityMost = 40;

	private static readonly Uri CommunityList = new("https://gist.githubusercontent.com/C4illin/e8c5cf365d816f2640242bf01d8d3675/raw/Steam%20Codes");
	private static readonly Uri KeyList = new("https://www.gamerpower.com/api/giveaways?platform=steam");

	/// <summary>Apps the Steam store lists at 100% off, or null when it didn't answer.</summary>
	internal static async Task<List<uint>?> SearchStore(string country) {
		Uri request = new($"https://store.steampowered.com/search/results/?query&start=0&count=100&maxprice=free&specials=1&infinite=1&l=english&cc={country}");
		JsonElement? answer = await GetJson(request).ConfigureAwait(false);

		if ((answer == null) || !StoreItems.TryGet(answer.Value, "results_html", out JsonElement html) || (html.ValueKind != JsonValueKind.String)) {
			return null;
		}

		return Parsing.SearchAppIDs(html.GetString() ?? "");
	}

	/// <summary>New entries of the community list, or null when it didn't answer.</summary>
	internal static async Task<(List<uint> Apps, List<uint> Subs, int Lines)?> ReadCommunity(int seen) {
		if (ASF.WebBrowser == null) {
			return null;
		}

		StreamResponse? response = await ASF.WebBrowser.UrlGetToStream(CommunityList, maxTries: 2).ConfigureAwait(false);

		if (response == null) {
			return null;
		}

		await using (response.ConfigureAwait(false)) {
			if (response.Content == null) {
				return null;
			}

			using StreamReader reader = new(response.Content);

			return Parsing.CommunityList(await reader.ReadToEndAsync(CancellationToken.None).ConfigureAwait(false), seen, CommunityMost);
		}
	}

	/// <summary>Steam key giveaways on other sites (GamerPower's list), or null when it didn't answer.</summary>
	internal static async Task<List<KeyGiveaway>?> ReadKeys() {
		JsonElement? answer = await GetJson(KeyList).ConfigureAwait(false);

		if (answer is not { ValueKind: JsonValueKind.Array } list) {
			return null;
		}

		List<KeyGiveaway> result = [];

		foreach (JsonElement item in list.EnumerateArray()) {
			string title = StoreItems.Text(item, "title");
			string url = StoreItems.Text(item, "gamerpower_url");

			// Giveaways on Steam itself are found (and claimed) by the other sources
			if (!title.Contains("Key", StringComparison.OrdinalIgnoreCase) || !url.StartsWith("https://www.gamerpower.com/", StringComparison.Ordinal)) {
				continue;
			}

			string art = StoreItems.Text(item, "thumbnail");
			string worth = StoreItems.Text(item, "worth");
			string ends = StoreItems.Text(item, "end_date");

			result.Add(
				new KeyGiveaway {
					Title = title,
					Url = url,
					Art = art.StartsWith("https://www.gamerpower.com/", StringComparison.Ordinal) ? art : "",
					Worth = worth == "N/A" ? "" : worth,
					Ends = ends == "N/A" ? "" : ends
				}
			);
		}

		return result;
	}

	/// <summary>
	///     Asks Steam's store about apps and packages. Returns what can be claimed for nothing right now and the apps Steam
	///     answered for, or null when a request failed.
	/// </summary>
	internal static async Task<(List<Offer> Offers, HashSet<uint> Answered)?> LookUp(IEnumerable<uint> appIDs, IEnumerable<uint> subIDs, string country) {
		HashSet<uint> apps = [.. appIDs];
		List<Offer> offers = [];
		HashSet<uint> answered = [];

		foreach (List<uint> batch in Batches(subIDs)) {
			JsonElement? answer = await GetJson(StoreItems.BuildRequest([], batch, country)).ConfigureAwait(false);

			if (answer == null) {
				return null;
			}

			foreach (uint appID in StoreItems.Read(answer.Value).PackageApps) {
				apps.Add(appID);
			}
		}

		foreach (List<uint> batch in Batches(apps)) {
			JsonElement? answer = await GetJson(StoreItems.BuildRequest(batch, [], country)).ConfigureAwait(false);

			if (answer == null) {
				return null;
			}

			(List<Offer> found, _, HashSet<uint> seen) = StoreItems.Read(answer.Value);
			offers.AddRange(found);

			foreach (uint appID in seen) {
				answered.Add(appID);
			}
		}

		return (offers, answered);
	}

	/// <summary>Whether a game has achievements, or null when Steam's store doesn't say.</summary>
	internal static async Task<bool?> HasAchievements(uint appID, string country) {
		JsonElement? answer = await GetJson(StoreItems.BuildRequest([appID], [], country)).ConfigureAwait(false);

		return answer != null ? StoreItems.HasAchievements(answer.Value, appID) : null;
	}

	private static List<List<uint>> Batches(IEnumerable<uint> ids) {
		List<List<uint>> result = [];

		foreach (uint id in ids) {
			if ((result.Count == 0) || (result[result.Count - 1].Count >= StoreItems.BatchSize)) {
				result.Add([]);
			}

			result[result.Count - 1].Add(id);
		}

		return result;
	}

	private static async Task<JsonElement?> GetJson(Uri request) {
		if (ASF.WebBrowser == null) {
			return null;
		}

		ObjectResponse<JsonElement>? response = await ASF.WebBrowser.UrlGetToJsonObject<JsonElement>(request, maxTries: 2).ConfigureAwait(false);

		return response?.Content;
	}
}
