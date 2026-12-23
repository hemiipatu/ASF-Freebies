using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace ASFFreebiesPlugin.Core;

/// <summary>Reads Steam's IStoreBrowseService/GetItems answers: the one place that decides whether something is free.</summary>
internal static class StoreItems {
	internal const int BatchSize = 50;

	private const string ArtBase = "https://shared.akamai.steamstatic.com/store_item_assets/";

	// The store's own number for "Steam Achievements"
	private const int AchievementsCategory = 22;

	// Steam's EStoreAppType
	private const int TypeDemo = 1;
	private const int TypeDlc = 4;
	private const int TypeMusic = 11;
	private const int TypeBeta = 12;

	internal static string AppKey(uint appID) => "app/" + appID.ToString(CultureInfo.InvariantCulture);
	internal static string SubKey(uint subID) => "sub/" + subID.ToString(CultureInfo.InvariantCulture);

	internal static Uri BuildRequest(IReadOnlyList<uint> appIDs, IReadOnlyList<uint> subIDs, string country) {
		StringBuilder json = new("{\"ids\":[");
		bool first = true;

		foreach (uint appID in appIDs) {
			Append("appid", appID);
		}

		foreach (uint subID in subIDs) {
			Append("packageid", subID);
		}

		json.Append("],\"context\":{\"language\":\"english\",\"country_code\":\"").Append(country);
		json.Append("\"},\"data_request\":{\"include_assets\":true,\"include_reviews\":true,\"include_tag_count\":20,\"include_categories\":true,\"include_all_purchase_options\":true}}");

		return new Uri("https://api.steampowered.com/IStoreBrowseService/GetItems/v1/?input_json=" + Uri.EscapeDataString(json.ToString()));

		void Append(string name, uint id) {
			if (!first) {
				json.Append(',');
			}

			first = false;
			json.Append("{\"").Append(name).Append("\":").Append(id.ToString(CultureInfo.InvariantCulture)).Append('}');
		}
	}

	/// <summary>Whether the store lists achievements for an app, or null when the answer doesn't say.</summary>
	internal static bool? HasAchievements(JsonElement root, uint appID) {
		if (!TryGet(root, "response", out JsonElement response) || !TryGet(response, "store_items", out JsonElement items) || (items.ValueKind != JsonValueKind.Array)) {
			return null;
		}

		foreach (JsonElement item in items.EnumerateArray()) {
			if ((Number(item, "item_type") != 0) || (Number(item, "id") != appID) || (Number(item, "success") != 1) || !TryGet(item, "categories", out JsonElement categories)) {
				continue;
			}

			if (TryGet(categories, "feature_categoryids", out JsonElement features) && (features.ValueKind == JsonValueKind.Array)) {
				foreach (JsonElement feature in features.EnumerateArray()) {
					if ((feature.ValueKind == JsonValueKind.Number) && feature.TryGetInt32(out int id) && (id == AchievementsCategory)) {
						return true;
					}
				}
			}

			return false;
		}

		return null;
	}

	/// <summary>
	///     Splits an answer into the offers it holds, the apps inside free packages (which need a lookup of their own, as a
	///     package's answer has no normal price or base game) and the apps Steam answered for.
	/// </summary>
	internal static (List<Offer> Offers, HashSet<uint> PackageApps, HashSet<uint> Answered) Read(JsonElement root) {
		List<Offer> offers = [];
		HashSet<uint> packageApps = [];
		HashSet<uint> answered = [];

		if (!TryGet(root, "response", out JsonElement response) || !TryGet(response, "store_items", out JsonElement items) || (items.ValueKind != JsonValueKind.Array)) {
			return (offers, packageApps, answered);
		}

		foreach (JsonElement item in items.EnumerateArray()) {
			bool package = Number(item, "item_type") == 1;

			if (!package) {
				answered.Add((uint) Number(item, "id"));
			}

			if (Number(item, "success") != 1) {
				continue;
			}

			if (package) {
				if (TryGet(item, "best_purchase_option", out JsonElement option) && IsFreeOption(option) && TryGet(item, "included_appids", out JsonElement apps)) {
					packageApps.UnionWith(Numbers(apps).Where(static appID => appID != 0));
				}

				continue;
			}

			Offer? offer = ReadApp(item);

			if (offer != null) {
				offers.Add(offer);
			}
		}

		return (offers, packageApps, answered);
	}

	private static Offer? ReadApp(JsonElement item) {
		uint appID = (uint) Number(item, "appid");

		if (appID == 0) {
			return null;
		}

		int type = (int) Number(item, "type");
		JsonElement? kept = FindKeepOption(item);
		Offer offer = new() { AppID = appID, Name = Text(item, "name") };

		if (kept is { } option) {
			offer.SubID = (uint) Number(option, "packageid");
			offer.Key = SubKey(offer.SubID);
			offer.Kind = type is TypeDlc or TypeMusic ? OfferKind.Dlc : OfferKind.Game;
			offer.Price = Text(option, "formatted_original_price");
			offer.PriceMinor = Number(option, "original_price_in_cents");
			offer.Ends = Number(option, "free_to_keep_ends");
		} else if (IsTrue(item, "is_free") && !TryGet(item, "best_purchase_option", out _)) {
			// "is_free" also marks paid games with a free part, but those have a price to pay
			offer.Key = AppKey(appID);

			offer.Kind = type switch {
				TypeDemo => OfferKind.Demo,
				TypeBeta => OfferKind.Playtest,
				_ => OfferKind.AlwaysFree
			};
		} else {
			return null;
		}

		if (TryGet(item, "related_items", out JsonElement related)) {
			offer.BaseAppID = (uint) Number(related, "parent_appid");
		}

		if (TryGet(item, "reviews", out JsonElement reviews) && TryGet(reviews, "summary_filtered", out JsonElement summary) && (Number(summary, "review_count") >= 10)) {
			offer.Review = (int) Number(summary, "percent_positive");
		}

		ReadIDs(item, "tagids", offer.Tags);
		ReadIDs(item, "content_descriptorids", offer.Descriptors);

		if (TryGet(item, "assets", out JsonElement assets)) {
			string format = Text(assets, "asset_url_format");
			string header = Text(assets, "header");

			if ((format.Length > 0) && (header.Length > 0)) {
				offer.Art = ArtBase + format.Replace("${FILENAME}", header, StringComparison.Ordinal);
			}
		}

		return offer;
	}

	private static JsonElement? FindKeepOption(JsonElement item) {
		if (TryGet(item, "best_purchase_option", out JsonElement best) && IsKeep(best)) {
			return best;
		}

		if (TryGet(item, "purchase_options", out JsonElement options) && (options.ValueKind == JsonValueKind.Array)) {
			foreach (JsonElement option in options.EnumerateArray()) {
				if (IsKeep(option)) {
					return option;
				}
			}
		}

		return null;
	}

	private static bool IsKeep(JsonElement option) => IsTrue(option, "is_free_to_keep") && (Number(option, "packageid") != 0) && IsFreeOption(option);
	private static bool IsFreeOption(JsonElement option) => TryGet(option, "final_price_in_cents", out _) && (Number(option, "final_price_in_cents") == 0);

	private static void ReadIDs(JsonElement item, string name, List<uint> target) {
		if (TryGet(item, name, out JsonElement values)) {
			target.AddRange(Numbers(values));
		}
	}

	/// <summary>The IDs in a list; anything else in it is left out, and nothing comes of a value that isn't a list.</summary>
	internal static IEnumerable<uint> Numbers(JsonElement values) =>
		values.ValueKind == JsonValueKind.Array
			? values.EnumerateArray().Select(static value => (value.ValueKind == JsonValueKind.Number) && value.TryGetUInt32(out uint id) ? id : (uint?) null).OfType<uint>()
			: [];

	internal static bool TryGet(JsonElement element, string name, out JsonElement value) {
		if (element.ValueKind == JsonValueKind.Object) {
			// JsonElement.TryGetProperty is dropped from ASF 6's trimmed build; like it, the last of several with the same name counts
			value = element.EnumerateObject().LastOrDefault(property => string.Equals(property.Name, name, StringComparison.Ordinal)).Value;

			return value.ValueKind != JsonValueKind.Undefined;
		}

		value = default(JsonElement);

		return false;
	}

	internal static string Text(JsonElement element, string name) => TryGet(element, name, out JsonElement value) && (value.ValueKind == JsonValueKind.String) ? value.GetString() ?? "" : "";

	/// <summary>A whole number that Steam sends either as a number or, for prices, as text. 0 when it's missing.</summary>
	internal static long Number(JsonElement element, string name) {
		if (!TryGet(element, name, out JsonElement value)) {
			return 0;
		}

		return value.ValueKind switch {
			JsonValueKind.Number when value.TryGetInt64(out long number) => number,
			JsonValueKind.String when long.TryParse(value.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out long number) => number,
			_ => 0
		};
	}

	private static bool IsTrue(JsonElement element, string name) => TryGet(element, name, out JsonElement value) && (value.ValueKind == JsonValueKind.True);
}
