using System;
using System.Collections.Generic;
using System.Text.Json;
using ASFFreebiesPlugin.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ASFFreebiesPlugin.Tests;

[TestClass]
public sealed class StoreItemsTests {
	// Shapes taken from Steam's own answers, with made-up names and IDs
	private const string KeepGame = """
		{"item_type":0,"id":100,"success":1,"visible":true,"name":"Lanternfield","appid":100,"type":0,"tagids":[19,492],"content_descriptorids":[2,5],
		"reviews":{"summary_filtered":{"review_count":120,"percent_positive":87}},
		"assets":{"asset_url_format":"steam/apps/100/${FILENAME}?t=1","header":"header.jpg"},
		"best_purchase_option":{"packageid":900,"final_price_in_cents":"0","original_price_in_cents":"899","formatted_original_price":"£8.99","is_free_to_keep":true,"free_to_keep_ends":1800000000}}
		""";

	private const string KeepDlc = """
		{"item_type":0,"id":101,"success":1,"name":"Harbour Set","appid":101,"type":4,"related_items":{"parent_appid":55},
		"best_purchase_option":{"packageid":901,"final_price_in_cents":"0","original_price_in_cents":"699","formatted_original_price":"£6.99","is_free_to_keep":true}}
		""";

	private static (List<Offer> Offers, HashSet<uint> PackageApps, HashSet<uint> Answered) Read(params string[] items) {
		using JsonDocument document = JsonDocument.Parse("{\"response\":{\"store_items\":[" + string.Join(',', items) + "]}}");

		return StoreItems.Read(document.RootElement);
	}

	[TestMethod]
	public void ReadsAGameThatIsFreeToKeep() {
		Offer offer = Read(KeepGame).Offers[0];

		Assert.AreEqual("sub/900", offer.Key);
		Assert.AreEqual(OfferKind.Game, offer.Kind);
		Assert.AreEqual("£8.99", offer.Price);
		Assert.AreEqual(899, offer.PriceMinor);
		Assert.AreEqual(1800000000, offer.Ends);
		Assert.AreEqual(87, offer.Review);
		Assert.HasCount(2, offer.Tags);
		Assert.HasCount(2, offer.Descriptors);
		Assert.AreEqual("https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/100/header.jpg?t=1", offer.Art);
	}

	[TestMethod]
	public void ReadsDlcWithItsBaseGame() {
		Offer offer = Read(KeepDlc).Offers[0];

		Assert.AreEqual(OfferKind.Dlc, offer.Kind);
		Assert.AreEqual(55u, offer.BaseAppID);
		Assert.AreEqual(0, offer.Ends);
		Assert.AreEqual(-1, offer.Review);
	}

	[TestMethod]
	public void FindsAKeepOfferBehindAnotherPurchaseOption() {
		Offer offer = Read("""{"item_type":0,"id":7,"success":1,"name":"A","appid":7,"type":0,"best_purchase_option":{"packageid":1,"final_price_in_cents":"499"},"purchase_options":[{"packageid":1,"final_price_in_cents":"499"},{"packageid":2,"final_price_in_cents":"0","is_free_to_keep":true}]}""").Offers[0];

		Assert.AreEqual("sub/2", offer.Key);
	}

	[TestMethod]
	[DataRow(0, OfferKind.AlwaysFree)]
	[DataRow(1, OfferKind.Demo)]
	[DataRow(4, OfferKind.AlwaysFree)]
	[DataRow(12, OfferKind.Playtest)]
	public void ReadsAlwaysFreeAppsByType(int type, string kind) {
		Offer offer = Read($$"""{"item_type":0,"id":7,"success":1,"name":"A","appid":7,"type":{{type}},"is_free":true}""").Offers[0];

		Assert.AreEqual("app/7", offer.Key);
		Assert.AreEqual(kind, offer.Kind);
	}

	[TestMethod]
	[DataRow("""{"item_type":0,"id":7,"success":1,"name":"Paid","appid":7,"type":0,"best_purchase_option":{"packageid":1,"final_price_in_cents":"499"}}""")]
	[DataRow("""{"item_type":0,"id":7,"success":1,"name":"Free weekend, still paid","appid":7,"type":0,"is_free":true,"best_purchase_option":{"packageid":1,"final_price_in_cents":"499"}}""")]
	[DataRow("""{"item_type":0,"id":7,"success":1,"name":"Not released","appid":7,"type":0}""")]
	[DataRow("""{"item_type":0,"id":7,"success":15}""")]
	public void LeavesOutWhatIsNotFree(string item) {
		(List<Offer> offers, _, HashSet<uint> answered) = Read(item);

		Assert.IsEmpty(offers);
		Assert.Contains(7u, answered);
	}

	[TestMethod]
	public void FollowsOnlyFreePackagesToTheirApps() {
		HashSet<uint> apps = Read(
			"""{"item_type":1,"id":900,"success":1,"included_appids":[100],"best_purchase_option":{"packageid":900,"final_price_in_cents":"0"}}""",
			"""{"item_type":1,"id":901,"success":1,"included_appids":[200],"best_purchase_option":{"packageid":901,"final_price_in_cents":"499"}}""",
			"""{"item_type":1,"id":902,"success":15}"""
		).PackageApps;

		Assert.HasCount(1, apps);
		Assert.Contains(100u, apps);
	}

	[TestMethod]
	[DataRow("{}")]
	[DataRow("[]")]
	[DataRow("""{"response":{}}""")]
	[DataRow("""{"response":{"store_items":{}}}""")]
	public void EmptyAnswersHoldNothing(string json) {
		using JsonDocument document = JsonDocument.Parse(json);

		Assert.IsEmpty(StoreItems.Read(document.RootElement).Offers);
	}

	[TestMethod]
	public void BuildsOneRequestForAppsAndPackages() {
		string request = Uri.UnescapeDataString(StoreItems.BuildRequest([1, 2], [3], "GB").Query);

		StringAssert.Contains(request, "\"ids\":[{\"appid\":1},{\"appid\":2},{\"packageid\":3}]");
		StringAssert.Contains(request, "\"country_code\":\"GB\"");
	}

	[TestMethod]
	[DataRow("""{"item_type":0,"id":5,"success":1,"categories":{"feature_categoryids":[23,22]}}""", true)]
	[DataRow("""{"item_type":0,"id":5,"success":1,"categories":{"feature_categoryids":[23]}}""", false)]
	[DataRow("""{"item_type":0,"id":5,"success":1,"categories":{"supported_player_categoryids":[2]}}""", false)]
	[DataRow("""{"item_type":0,"id":5,"success":1}""", null)]
	[DataRow("""{"item_type":0,"id":5,"success":42}""", null)]
	[DataRow("""{"item_type":0,"id":6,"success":1,"categories":{"feature_categoryids":[22]}}""", null)]
	[DataRow("""{"item_type":1,"id":5,"success":1,"categories":{"feature_categoryids":[22]}}""", null)]
	public void SaysWhetherAGameHasAchievements(string item, bool? expected) {
		using JsonDocument document = JsonDocument.Parse("{\"response\":{\"store_items\":[" + item + "]}}");

		Assert.AreEqual(expected, StoreItems.HasAchievements(document.RootElement, 5));
	}
}
