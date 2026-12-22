using System;
using System.Collections.Generic;
using ASFFreebiesPlugin.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ASFFreebiesPlugin.Tests;

[TestClass]
public sealed class ParsingTests {
	[TestMethod]
	public void ReadsAppsFromTheStoreSearch() =>
		CollectionAssert.AreEqual(new List<uint> { 10, 20 }, Parsing.SearchAppIDs("<a data-ds-appid=\"10\"></a><a data-ds-appid=\"20\"></a><a data-ds-appid=\"30,40\"></a><a data-ds-appid=\"10\"></a><a data-ds-appid=\""));

	[TestMethod]
	[DataRow("730", false, 730u)]
	[DataRow(" 730 ", false, 730u)]
	[DataRow("a/730", false, 730u)]
	[DataRow("APP/730", false, 730u)]
	[DataRow("s/54321", true, 54321u)]
	[DataRow("sub/54321", true, 54321u)]
	[DataRow("https://store.steampowered.com/app/730/Counter_Strike/?l=english", false, 730u)]
	[DataRow("store.steampowered.com/sub/54321?x=1", true, 54321u)]
	public void ReadsIDsAndLinks(string text, bool isSub, uint id) {
		Assert.IsTrue(Parsing.TryLicence(text, out bool actualSub, out uint actualID));
		Assert.AreEqual(isSub, actualSub);
		Assert.AreEqual(id, actualID);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("0")]
	[DataRow("-5")]
	[DataRow("bundle/5")]
	[DataRow("app/")]
	[DataRow("hello")]
	[DataRow("https://example.com/app/730")]
	[DataRow("https://store.steampowered.com/bundle/5")]
	[DataRow("99999999999")]
	public void RefusesEverythingElse(string text) => Assert.IsFalse(Parsing.TryLicence(text, out _, out _));

	[TestMethod]
	public void FirstReadOfTheListTakesOnlyItsEnd() {
		(List<uint> apps, List<uint> subs, int lines) = Parsing.CommunityList("a/1\r\ns/2\r\n\r\na/3\r\nnonsense\r\na/4\r\n", 0, 3);

		CollectionAssert.AreEqual(new List<uint> { 3, 4 }, apps);
		Assert.IsEmpty(subs);
		Assert.AreEqual(5, lines);
	}

	[TestMethod]
	public void LaterReadsTakeOnlyNewLines() {
		(List<uint> apps, List<uint> subs, int lines) = Parsing.CommunityList("a/1\ns/2\na/3\ns/4", 2, 40);

		CollectionAssert.AreEqual(new List<uint> { 3 }, apps);
		CollectionAssert.AreEqual(new List<uint> { 4 }, subs);
		Assert.AreEqual(4, lines);
		Assert.IsEmpty(Parsing.CommunityList("a/1\ns/2\na/3\ns/4", 4, 40).Apps);
	}

	[TestMethod]
	public void AShorterListIsReadAgain() => CollectionAssert.AreEqual(new List<uint> { 9 }, Parsing.CommunityList("a/9", 50, 40).Apps);

	[TestMethod]
	public void AddsUpPricesInOneCurrency() {
		Assert.AreEqual("£17.98", Parsing.Total([("£12.99", 1299), ("£4.99", 499), ("9,99€", 999)], "£4.99"));
		Assert.AreEqual("9,99€", Parsing.Total([("£12.99", 1299), ("9,99€", 999)], "9,99€"));
		Assert.AreEqual("$5.05", Parsing.Total([("$5.05", 505)], "$5.05"));
		Assert.AreEqual("", Parsing.Total([], ""));
	}
}
