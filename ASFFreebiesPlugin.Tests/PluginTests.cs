using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using ArchiSteamFarm.Helpers.Json;
using ASFFreebiesPlugin.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ASFFreebiesPlugin.Tests;

[TestClass]
public sealed class PluginTests {
	private const string Page = "<html><body><script src=\"app.js\"></script></body></html>";

	[TestMethod]
	public void AddsTheMenuScriptOnce() {
		string page = AsfUiMenu.AddScript(Page, "1.2.3.4");

		StringAssert.Contains(page, "/Freebies/asf-ui-menu.js?v=1.2.3.4\" defer></script></body>");
		Assert.AreEqual(page, AsfUiMenu.AddScript(page, "1.2.3.4"));
	}

	[TestMethod]
	public void PicksTheNewestZipForTheRunningASF() {
		List<(string Name, Uri Url)> zips = [];

		foreach (string name in new[] { "ASFFreebiesPlugin-7.1.0.2-ASF-7.0.0.12.zip", "ASFFreebiesPlugin-7.1.0.10-ASF-7.0.0.12.zip", "ASFFreebiesPlugin-7.2.0.0-ASF-7.0.1.0.zip", "ASFFreebiesPlugin-7.9.0.0-ASF-7.0.0.12.zip.sha512", "SHA512SUMS" }) {
			zips.Add((name, new Uri("https://example.com/" + name)));
		}

		Assert.AreEqual(new Version(7, 1, 0, 10), FreebiesPlugin.PickZip(zips, new Version(7, 0, 0, 12))?.Version);
		Assert.IsNull(FreebiesPlugin.PickZip(zips, new Version(7, 0, 0, 99)));
	}

	[TestMethod]
	public void EachASFGetsItsOwnZipOfARelease() {
		List<(string Name, Uri Url)> zips = [];

		foreach (string name in new[] { "ASFFreebiesPlugin-7.1.0.6-ASF-7.0.0.12.zip", "ASFFreebiesPlugin-6.1.0.7-ASF-6.3.11.7.zip", "sha256sums.txt" }) {
			zips.Add((name, new Uri("https://example.com/" + name)));
		}

		Assert.AreEqual(new Version(7, 1, 0, 6), FreebiesPlugin.PickZip(zips, new Version(7, 0, 0, 12))?.Version);
		Assert.AreEqual(new Version(6, 1, 0, 7), FreebiesPlugin.PickZip(zips, new Version(6, 3, 11, 7))?.Version);
	}

	[TestMethod]
	public void AnUpdateKeepsEverythingInTheDataFolder() {
		string root = Directory.CreateTempSubdirectory("freebies-").FullName;

		try {
			string old = Path.Join(root, "old");
			string data = Path.Join(root, "data");
			Directory.CreateDirectory(Path.Join(old, "collections"));
			Directory.CreateDirectory(data);
			File.WriteAllText(Path.Join(old, "settings.json"), "rules");
			File.WriteAllText(Path.Join(old, "state.json"), "older");
			File.WriteAllText(Path.Join(old, "collections", "Alpha-uc-1.json"), "copy");
			File.WriteAllText(Path.Join(data, "state.json"), "newer");

			Storage.CopyMissing(old, data);

			Assert.AreEqual("rules", File.ReadAllText(Path.Join(data, "settings.json")));
			Assert.AreEqual("newer", File.ReadAllText(Path.Join(data, "state.json")));
			Assert.AreEqual("copy", File.ReadAllText(Path.Join(data, "collections", "Alpha-uc-1.json")));
		} finally {
			Directory.Delete(root, true);
		}
	}

	[TestMethod]
	public async Task AddingWithoutBotsSaysWhy() {
		(bool success, string message) = await Engine.Add([], "440").ConfigureAwait(false);

		Assert.IsFalse(success);
		Assert.AreEqual("There are no bots.", message);
	}

	[TestMethod]
	public void SavedStateReadsBack() {
		SavedState state = new() { ChangeNumber = 5, CommunityLines = 6 };
		state.Offers.Add(new Offer { Key = "sub/1", Name = "A", Tags = [1, 2] });
		state.Bots.Add(new BotRecord { Name = "Alpha", Rules = new ClaimRules { Demos = true }, Attempts = [7], Marks = [new Mark { Key = "sub/1", State = Mark.Force, Forced = true }] });

		SavedState? copy = state.ToJsonText().ToJsonObject<SavedState>();
		Assert.IsNotNull(copy);
		Assert.AreEqual(5u, copy.ChangeNumber);
		Assert.AreEqual("A", copy.Offers[0].Name);
		Assert.IsTrue(copy.Bots[0].Rules?.Demos);
		Assert.IsTrue(copy.Bots[0].Marks[0].Forced);
		Assert.AreEqual(7, copy.Bots[0].Attempts[0]);
	}
}
