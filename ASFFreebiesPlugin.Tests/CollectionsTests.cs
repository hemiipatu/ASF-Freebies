using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using ASFFreebiesPlugin.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SteamKit2;
using SteamKit2.Internal;
using SteamKit2.WebUI.Internal;

namespace ASFFreebiesPlugin.Tests;

/// <summary>Checks the plugin's own encoding against SteamKit2's messages, which are complete here but not inside ASF.</summary>
[TestClass]
public sealed class CollectionsTests {
	private static byte[] Answer(ulong job, EResult result, params (string Key, string Value, bool Deleted)[] entries) {
		CCloudConfigStore_NamespaceData data = new() { enamespace = 1, version = 77, horizon = 5 };

		foreach ((string key, string value, bool deleted) in entries) {
			data.entries.Add(new CCloudConfigStore_Entry { key = key, value = value, is_deleted = deleted, timestamp = 1700000000, version = 300 });
		}

		ClientMsgProtobuf<CCloudConfigStore_Download_Response> message = new(EMsg.ServiceMethodResponse) { TargetJobID = job };
		message.ProtoHeader.eresult = (int) result;
		message.ProtoHeader.target_job_name = Collections.DownloadMethod;
		message.Body.data.Add(data);

		return message.Serialize();
	}

	[TestMethod]
	public void SteamKitReadsTheRequest() {
		SteamService.Request request = new(Collections.DownloadMethod, Collections.BuildDownload(), 1234567890123) { SessionID = 42, SteamID = new SteamID(76561190000000101) };
		ClientMsgProtobuf<CCloudConfigStore_Download_Request> message = new(new PacketClientMsgProtobuf(EMsg.ServiceMethodCallFromClient, request.Serialize()));

		Assert.AreEqual(Collections.DownloadMethod, message.ProtoHeader.target_job_name);
		Assert.AreEqual(1234567890123ul, message.ProtoHeader.jobid_source);
		Assert.AreEqual(76561190000000101ul, message.ProtoHeader.steamid);
		Assert.AreEqual(42, message.ProtoHeader.client_sessionid);
		Assert.HasCount(1, message.Body.versions);
		Assert.AreEqual(1u, message.Body.versions[0].enamespace);
		Assert.AreEqual(0ul, message.Body.versions[0].version);
	}

	[TestMethod]
	public void ReadsCollectionsFromSteamKitsAnswer() {
		byte[] packet = Answer(
			5, EResult.OK,
			("user-collections.uc-abc", """{"id":"uc-abc","name":"Càfé 🎮","added":[10,20,30],"removed":[]}""", false),
			("user-collections.uc-dyn", """{"id":"uc-dyn","name":"Co-op","added":[],"removed":[],"filterSpec":{"nFormatVersion":2}}""", false),
			("user-collections.favorite", """{"id":"favorite","added":[10],"removed":[]}""", false),
			("user-collections.uc-gone", "", true),
			("user-collections.uc-bad", "not json", false),
			("showcases.1", """{"id":"x"}""", false)
		);

		(EResult result, byte[] body) = SteamService.ReadAnswer(packet);
		(List<SteamCollection> collections, ulong version, int entries, int unreadable) = Collections.Read(body);

		Assert.AreEqual(EResult.OK, result);
		Assert.AreEqual(6, entries);
		Assert.AreEqual(1, unreadable);
		Assert.AreEqual(77ul, version);
		CollectionAssert.AreEqual(new List<(string, string, int, bool, ulong)> { ("uc-abc", "Càfé 🎮", 3, false, 1700000000), ("uc-dyn", "Co-op", 0, true, 1700000000), ("favorite", "", 1, false, 1700000000) }, collections.Select(static c => (c.ID, c.Name, c.Games, c.Dynamic, c.Timestamp)).ToList());
	}

	[TestMethod]
	public void ReadsARefusal() => Assert.AreEqual(EResult.AccessDenied, SteamService.ReadAnswer(Answer(5, EResult.AccessDenied)).Result);

	[TestMethod]
	public void CutShortAnswersAreRefused() {
		(_, byte[] body) = SteamService.ReadAnswer(Answer(5, EResult.OK, ("user-collections.uc-abc", "{}", false)));

		Assert.ThrowsExactly<InvalidDataException>(() => Collections.Read(body[..^3]));
		Assert.ThrowsExactly<InvalidDataException>(() => SteamService.ReadAnswer([1, 2, 3]));
		Assert.ThrowsExactly<InvalidDataException>(() => SteamService.ReadAnswer([1, 2, 3, 4, 255, 0, 0, 0, 1]));
	}

	[TestMethod]
	public void IgnoresAnswersToOthers() => new SteamService().HandleMsg(new PacketClientMsgProtobuf(EMsg.ServiceMethodResponse, Answer(99, EResult.OK)));

	// ---------- saving, against a stand-in for Steam that refuses saves based on an old version ----------
	private sealed class FakeSteam {
		internal readonly Dictionary<string, CCloudConfigStore_Entry> Entries = [];
		internal ulong Version = 300;
		internal readonly HashSet<string> Damaged = [];
		internal int Uploads;
		internal int ConflictsLeft;
		internal EResult UploadResult = EResult.OK;

		internal void Put(string key, string value) => Entries[key] = new CCloudConfigStore_Entry { key = key, value = value, timestamp = 1700000000, version = Version };

		internal Task<(EResult Result, byte[] Body)> Call(string method, byte[] body) {
			using MemoryStream input = new(body);
			using MemoryStream output = new();

			if (method == Collections.DownloadMethod) {
				CCloudConfigStore_NamespaceData data = new() { enamespace = 1, version = Version };
				data.entries.AddRange(Entries.Values.Where(entry => !Damaged.Contains(entry.key)));
				using MemoryStream space = new();
				ProtoBuf.Serializer.Serialize(space, data);

				foreach (string key in Damaged) {
					// What 7.1.0.1 left behind: the timestamp as a varint
					using MemoryStream entry = new();
					Wire.WriteBytes(entry, 1, System.Text.Encoding.UTF8.GetBytes(key));
					Wire.WriteBytes(entry, 3, System.Text.Encoding.UTF8.GetBytes(Entries[key].value));
					Wire.WriteNumber(entry, 4, Entries[key].timestamp);
					Wire.WriteBytes(space, 3, entry.ToArray());
				}

				Wire.WriteBytes(output, 1, space.ToArray());

				return Task.FromResult((EResult.OK, output.ToArray()));
			}

			Assert.AreEqual("CloudConfigStore.Upload#1", method);
			Uploads++;

			if (ConflictsLeft > 0) {
				// Another device saved something first
				ConflictsLeft--;
				Version++;
				Put("user-collections.uc-other", """{"id":"uc-other","name":"Other","added":[1],"removed":[]}""");
			}

			CCloudConfigStore_Upload_Request request = ProtoBuf.Serializer.Deserialize<CCloudConfigStore_Upload_Request>(input);
			CCloudConfigStore_NamespaceData sent = request.data.Single();

			// Reading is lenient about how a number is written and Steam's app isn't, so compare the bytes themselves
			ProtoBuf.Serializer.Serialize(output, request);
			CollectionAssert.AreEqual(output.ToArray(), body);
			Assert.AreEqual(1u, sent.enamespace);

			if (sent.version != Version) {
				return Task.FromResult((EResult.RemoteFileConflict, Array.Empty<byte>()));
			}

			if (UploadResult == EResult.OK) {
				Version++;

				foreach (CCloudConfigStore_Entry entry in sent.entries) {
					Assert.IsFalse(entry.is_deleted);
					Assert.IsGreaterThan(1700000000u, entry.timestamp);
					Entries[entry.key] = entry;
					Damaged.Remove(entry.key);
				}
			}

			return Task.FromResult((UploadResult, Array.Empty<byte>()));
		}

		internal Task<string?> Add(string name, uint appID, bool copy = true) => Collections.Add(Call, name, appID, _ => copy);
	}

	private const string Mine = "user-collections.uc-mine";
	private const string MineJson = """{"id":"uc-mine","name":"Freebies","added":[10,20],"removed":[5],"extra":{"keep":"é"}}""";

	private static List<uint> Added(CCloudConfigStore_Entry entry) => [.. JsonDocument.Parse(entry.value).RootElement.GetProperty("added").EnumerateArray().Select(static game => game.GetUInt32())];

	[TestMethod]
	public async Task MakesTheCollectionThenReusesIt() {
		FakeSteam steam = new();

		Assert.IsNull(await steam.Add("Free \"stuff\" 🎮", 440));
		Assert.IsNull(await steam.Add("free \"stuff\" 🎮", 570));

		CCloudConfigStore_Entry entry = steam.Entries.Values.Single();
		JsonElement root = JsonDocument.Parse(entry.value).RootElement;
		Assert.AreEqual("Free \"stuff\" 🎮", root.GetProperty("name").GetString());
		Assert.AreEqual(entry.key, "user-collections." + root.GetProperty("id").GetString());
		Assert.StartsWith("user-collections.uc-", entry.key);
		CollectionAssert.AreEqual(new List<uint> { 440, 570 }, Added(entry));
	}

	[TestMethod]
	public async Task OnlyAddsToTheNamedCollection() {
		FakeSteam steam = new();
		steam.Put(Mine, MineJson);
		steam.Put("user-collections.uc-two", """{"id":"uc-two","name":"Two","added":[1],"removed":[]}""");
		steam.Put("user-collections.favorite", """{"id":"favorite","name":"Freebies","added":[2],"removed":[]}""");

		Assert.IsNull(await steam.Add("Freebies", 30));

		CollectionAssert.AreEqual(new List<uint> { 10, 20, 30 }, Added(steam.Entries[Mine]));
		JsonElement root = JsonDocument.Parse(steam.Entries[Mine].value).RootElement;
		Assert.AreEqual("é", root.GetProperty("extra").GetProperty("keep").GetString());
		Assert.AreEqual(5, root.GetProperty("removed")[0].GetInt32());
		Assert.AreEqual("""{"id":"uc-two","name":"Two","added":[1],"removed":[]}""", steam.Entries["user-collections.uc-two"].value);
		Assert.AreEqual("""{"id":"favorite","name":"Freebies","added":[2],"removed":[]}""", steam.Entries["user-collections.favorite"].value);
	}

	[TestMethod]
	public async Task SavesNothingWhenTheGameIsAlreadyIn() {
		FakeSteam steam = new();
		steam.Put(Mine, MineJson);

		Assert.IsNull(await steam.Add("Freebies", 20));
		Assert.AreEqual(0, steam.Uploads);
	}

	[TestMethod]
	public async Task ReadsAgainWhenTheLibraryChanged() {
		FakeSteam steam = new() { ConflictsLeft = 2 };
		steam.Put(Mine, MineJson);

		Assert.IsNull(await steam.Add("Freebies", 30));
		Assert.AreEqual(3, steam.Uploads);
		CollectionAssert.AreEqual(new List<uint> { 10, 20, 30 }, Added(steam.Entries[Mine]));
		CollectionAssert.AreEqual(new List<uint> { 1 }, Added(steam.Entries["user-collections.uc-other"]));

		steam.ConflictsLeft = 99;
		Assert.AreEqual("the library kept changing at the same time", await steam.Add("Freebies", 40));
		Assert.AreEqual(6, steam.Uploads);
	}

	[TestMethod]
	public async Task LeavesTheCollectionAloneWhenUnsure() {
		FakeSteam steam = new();
		steam.Put(Mine, MineJson);
		Assert.IsNotNull(await steam.Add("Freebies", 30, copy: false));

		steam.Put(Mine, """{"id":"uc-mine","name":"Freebies","added":[],"removed":[],"filterSpec":{"nFormatVersion":2}}""");
		Assert.Contains("dynamic", await steam.Add("Freebies", 30) ?? "");

		steam.Put(Mine, """{"id":"uc-mine","name":"Freebies","added":"new form"}""");
		Assert.Contains("form", await steam.Add("Freebies", 30) ?? "");

		Assert.AreEqual(0, steam.Uploads);
	}

	[TestMethod]
	public async Task RepairsDamagedCollections() {
		FakeSteam steam = new() { ConflictsLeft = 1 };
		steam.Put(Mine, MineJson);
		steam.Put("user-collections.uc-two", """{"id":"uc-two","name":"Two","added":[1],"removed":[]}""");
		steam.Damaged.Add(Mine);

		Assert.Contains("freerepair", await steam.Add("Two", 5) ?? "");
		Assert.AreEqual(0, steam.Uploads);

		Assert.AreEqual((1, null), await Collections.Repair(steam.Call));
		Assert.IsEmpty(steam.Damaged);
		Assert.AreEqual(MineJson, steam.Entries[Mine].value);
		Assert.AreEqual(1700000000u, steam.Entries["user-collections.uc-two"].timestamp);

		Assert.AreEqual((0, null), await Collections.Repair(steam.Call));
		Assert.IsNull(await steam.Add("Two", 5));
	}

	[TestMethod]
	public void RequestsMatchSteamKitsBytes() {
		CCloudConfigStore_Download_Request request = new();
		request.versions.Add(new CCloudConfigStore_NamespaceVersion { enamespace = 1, version = 0 });
		using MemoryStream expected = new();
		ProtoBuf.Serializer.Serialize(expected, request);

		CollectionAssert.AreEqual(expected.ToArray(), Collections.BuildDownload());
	}

	[TestMethod]
	public async Task SaysWhySteamDidNotSave() {
		FakeSteam steam = new() { UploadResult = EResult.AccessDenied };

		Assert.AreEqual("Steam didn't save Freebies (AccessDenied)", await steam.Add("Freebies", 30));
	}

	[TestMethod]
	public void OnlyGamesGoInACollection() {
		Assert.IsTrue(new Offer { AppID = 1, Kind = OfferKind.Game }.IsInLibrary);
		Assert.IsTrue(new Offer { AppID = 1, BaseAppID = 2, Kind = OfferKind.Demo }.IsInLibrary);
		Assert.IsFalse(new Offer { AppID = 1, BaseAppID = 2, Kind = OfferKind.Dlc }.IsInLibrary);
		Assert.IsFalse(new Offer { AppID = 1, BaseAppID = 2, Kind = OfferKind.AlwaysFree }.IsInLibrary);
		Assert.IsFalse(new Offer { AppID = 1, BaseAppID = 2, Kind = OfferKind.Playtest }.IsInLibrary);
		Assert.IsFalse(new Offer { SubID = 1 }.IsInLibrary);
	}

	[TestMethod]
	public void BadCollectionNamesBecomeTheDefault() {
		ClaimRules rules = new() { CollectionName = "  " };
		rules.Clamp();
		Assert.AreEqual("Freebies", rules.CollectionName);

		rules.CollectionName = " Mine ";
		rules.Clamp();
		Assert.AreEqual("Mine", rules.CollectionName);
		Assert.AreEqual("", rules.AchievementsCollection);

		rules.AchievementsCollection = " Trophies ";
		rules.Clamp();
		Assert.AreEqual("Trophies", rules.AchievementsCollection);
	}
}
