using System.Collections.Generic;
using System.Text.Json;
using ASFFreebiesPlugin.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SteamKit2;

namespace ASFFreebiesPlugin.Tests;

[TestClass]
public sealed class DecisionsTests {
	private const long Now = 1_800_000_000;

	private static Offer Game() => new() { Key = "sub/900", AppID = 100, SubID = 900, Kind = OfferKind.Game, Name = "A", Ends = Now + 3600, Review = 80 };
	private static AccountData Account() => new() { OwnedApps = [1], OwnedSubs = [2] };
	private static string StateOf(Offer offer, ClaimRules? rules = null, Mark? mark = null, AccountData? account = null, bool taken = false) => Decisions.Decide(offer, rules ?? new ClaimRules(), mark, account ?? Account(), taken, Now).State;

	[TestMethod]
	public void DefaultRulesTakeGiveawaysOnly() {
		Offer offer = Game();
		Assert.AreEqual(Decision.Queued, StateOf(offer));

		foreach (string kind in new[] { OfferKind.AlwaysFree, OfferKind.Demo, OfferKind.Playtest, OfferKind.Unknown }) {
			offer.Kind = kind;
			Assert.AreEqual(Decision.Skipped, StateOf(offer), kind);
		}
	}

	[TestMethod]
	public void EveryKindHasItsRule() {
		ClaimRules all = new() { AlwaysFree = true, Demos = true, Playtests = true };
		ClaimRules none = new() { Games = false, Dlc = false };
		Offer offer = Game();

		foreach (string kind in new[] { OfferKind.Game, OfferKind.Dlc, OfferKind.AlwaysFree, OfferKind.Demo, OfferKind.Playtest }) {
			offer.Kind = kind;
			Assert.AreEqual(Decision.Queued, StateOf(offer, all), kind);
			Assert.AreEqual(Decision.Skipped, StateOf(offer, none), kind);
		}

		Assert.AreEqual(Decision.Skipped, StateOf(offer, all, taken: true));
	}

	[TestMethod]
	public void NeverClaimsWhatIsOwned() {
		Assert.AreEqual(Decision.Owned, StateOf(Game(), account: new AccountData { OwnedApps = [100] }));
		Assert.AreEqual(Decision.Owned, StateOf(Game(), account: new AccountData { OwnedSubs = [900] }));
		Assert.AreEqual(Decision.Owned, StateOf(Game(), mark: new Mark { State = Mark.Force, Forced = true }, account: new AccountData { OwnedApps = [100] }));
	}

	[TestMethod]
	public void DlcNeedsItsGameUnlessAskedFor() {
		Offer offer = Game();
		offer.Kind = OfferKind.Dlc;
		offer.BaseAppID = 55;

		Assert.AreEqual(Decision.Skipped, StateOf(offer));
		Assert.AreEqual(Decision.Queued, StateOf(offer, account: new AccountData { OwnedApps = [55] }));
		Assert.AreEqual(Decision.Queued, StateOf(offer, mark: new Mark { State = Mark.Force, Forced = true }));
	}

	[TestMethod]
	public void DemosDoNotNeedTheirGame() {
		Offer offer = Game();
		offer.Kind = OfferKind.Demo;
		offer.BaseAppID = 55;

		Assert.AreEqual(Decision.Queued, StateOf(offer, new ClaimRules { Demos = true }));
	}

	[TestMethod]
	public void EndedOffersAreNotClaimedEvenWhenAskedFor() {
		Offer offer = Game();
		offer.Ends = Now;

		Assert.AreEqual(Decision.Ended, StateOf(offer));
		Assert.AreEqual(Decision.Ended, StateOf(offer, mark: new Mark { State = Mark.Force, Forced = true }));
	}

	[TestMethod]
	public void AskingOutranksRulesButSkippingOutranksThem() {
		ClaimRules off = new() { Enabled = false };

		Assert.AreEqual(Decision.Skipped, StateOf(Game(), off));
		Assert.AreEqual(Decision.Queued, StateOf(Game(), off, new Mark { State = Mark.Force, Forced = true }));
		Assert.AreEqual(Decision.Queued, StateOf(Game(), off, new Mark { State = Mark.Retry, Forced = true }));
		Assert.AreEqual(Decision.Skipped, StateOf(Game(), mark: new Mark { State = Mark.Skip }));
		Assert.AreEqual(Decision.Failed, StateOf(Game(), mark: new Mark { State = Mark.Failed }));
		Assert.AreEqual(Decision.Claimed, StateOf(Game(), mark: new Mark { State = Mark.Claimed }));
	}

	[TestMethod]
	public void LeavesOutAdultIgnoredAndBadlyReviewed() {
		Offer offer = Game();
		offer.Descriptors = [3];
		Assert.AreEqual(Decision.Skipped, StateOf(offer));
		Assert.AreEqual(Decision.Queued, StateOf(offer, new ClaimRules { SkipAdult = false }));

		offer.Descriptors = [2, 5];
		Assert.AreEqual(Decision.Queued, StateOf(offer));
		Assert.AreEqual(Decision.Skipped, StateOf(offer, new ClaimRules { MinReview = 81 }));
		Assert.AreEqual(Decision.Queued, StateOf(offer, new ClaimRules { MinReview = 80 }));

		offer.Review = -1;
		Assert.AreEqual(Decision.Queued, StateOf(offer, new ClaimRules { MinReview = 99 }));

		offer.Tags = [7];
		Assert.AreEqual(Decision.Skipped, StateOf(offer, account: new AccountData { IgnoredTags = [7] }));
		Assert.AreEqual(Decision.Skipped, StateOf(offer, account: new AccountData { IgnoredApps = [100] }));
		Assert.AreEqual(Decision.Skipped, StateOf(offer, account: new AccountData { IgnoredDescriptors = [2] }));
		Assert.AreEqual(Decision.Queued, StateOf(offer, new ClaimRules { SkipStoreIgnored = false }, account: new AccountData { IgnoredTags = [7] }));
	}

	[TestMethod]
	public void QueueGoesByRequestThenByEnd() {
		Offer soon = new() { Key = "sub/1", Ends = Now + 10 };
		Offer later = new() { Key = "sub/2", Ends = Now + 20 };
		Offer open = new() { Key = "app/3" };
		Offer asked = new() { Key = "app/4" };
		List<(Offer Offer, Mark? Mark)> queue = [(open, null), (later, null), (asked, new Mark { Forced = true }), (soon, null)];
		queue.Sort(Decisions.Compare);

		Assert.AreEqual("app/4 sub/1 sub/2 app/3", string.Join(' ', queue.ConvertAll(static entry => entry.Offer.Key)));
	}

	[TestMethod]
	public void PaceWaitsForTheOldestClaimToLeaveTheWindow() {
		List<long> attempts = [Now - 100, Now - 5000, Now - 50];

		Assert.AreEqual(0, Pace.NextAt(attempts, 0, 4, Now));
		Assert.AreEqual(Now - 5000 + Pace.Window + 60, Pace.NextAt(attempts, 0, 3, Now));
		Assert.AreEqual(Now - 100 + Pace.Window + 60, Pace.NextAt(attempts, 0, 2, Now));
		Assert.AreEqual(Now + 9000, Pace.NextAt(attempts, Now + 9000, 4, Now));
		Assert.AreEqual(0, Pace.NextAt([Now - 9000], Now - 1, 1, Now));
		Assert.AreEqual(3, Pace.Used(attempts, Now));
	}

	[TestMethod]
	public void ReadsSteamsAnswers() {
		Assert.AreEqual(ClaimOutcome.Claimed, Answers.ForSub(EResult.OK, EPurchaseResultDetail.NoDetail).Outcome);
		Assert.AreEqual(ClaimOutcome.Owned, Answers.ForSub(EResult.Fail, EPurchaseResultDetail.AlreadyPurchased).Outcome);
		Assert.AreEqual(ClaimOutcome.RateLimited, Answers.ForSub(EResult.Fail, EPurchaseResultDetail.RateLimited).Outcome);
		Assert.AreEqual(ClaimOutcome.Retry, Answers.ForSub(EResult.Timeout, EPurchaseResultDetail.Timeout).Outcome);
		Assert.AreEqual(ClaimOutcome.Failed, Answers.ForSub(EResult.Fail, EPurchaseResultDetail.RestrictedCountry).Outcome);
		Assert.AreEqual(ClaimOutcome.Failed, Answers.ForSub(EResult.AccessDenied, EPurchaseResultDetail.InvalidPackage).Outcome);
		Assert.AreEqual(ClaimOutcome.Failed, Answers.ForSub(EResult.Fail, EPurchaseResultDetail.NoDetail).Outcome);

		Assert.AreEqual(ClaimOutcome.Claimed, Answers.ForApp(EResult.OK, 1, 1).Outcome);
		Assert.AreEqual(ClaimOutcome.Owned, Answers.ForApp(EResult.OK, 1, 0).Outcome);
		Assert.AreEqual(ClaimOutcome.Failed, Answers.ForApp(EResult.OK, 0, 0).Outcome);
		Assert.AreEqual(ClaimOutcome.RateLimited, Answers.ForApp(EResult.RateLimitExceeded, 0, 0).Outcome);
	}

	[TestMethod]
	public void MergeAddsUpdatesAndEndsOffers() {
		List<Offer> known = [Game()];
		known[0].FoundAt = 5;
		known[0].Source = "feed";
		Offer updated = Game();
		updated.Ends = Now + 7200;
		Offer other = new() { Key = "app/3", AppID = 3, Kind = OfferKind.AlwaysFree };

		List<Offer> added = OfferList.Merge(known, [updated, other, other], [100, 3], static _ => "store", Now);
		Assert.HasCount(1, added);
		Assert.HasCount(2, known);
		Assert.AreEqual(5, known[0].FoundAt);
		Assert.AreEqual("feed", known[0].Source);
		Assert.AreEqual(Now + 7200, known[0].Ends);

		// Steam answered, but the giveaway is gone; the other app wasn't asked about
		OfferList.Merge(known, [], [100], static _ => "store", Now);
		Assert.AreEqual(Now, known[0].Ends);
		Assert.AreEqual(0, known[1].Ends);
	}

	[TestMethod]
	public void ReadsTheStoresAccountData() {
		using JsonDocument full = JsonDocument.Parse("""{"rgOwnedApps":[1,2],"rgOwnedPackages":[3],"rgIgnoredApps":{"4":0},"rgExcludedTags":[{"tagid":5,"name":"x"}],"rgExcludedContentDescriptorIDs":[1]}""");
		AccountData? data = Accounts.Read(full.RootElement);
		Assert.IsNotNull(data);
		Assert.Contains(2u, data.OwnedApps);
		Assert.Contains(4u, data.IgnoredApps);
		Assert.Contains(5u, data.IgnoredTags);
		Assert.Contains(1u, data.IgnoredDescriptors);

		// Nothing ignored is an empty list instead of an object
		using JsonDocument plain = JsonDocument.Parse("""{"rgOwnedApps":[1],"rgOwnedPackages":[],"rgIgnoredApps":[]}""");
		Assert.IsNotNull(Accounts.Read(plain.RootElement));

		using JsonDocument signedOut = JsonDocument.Parse("""{"rgOwnedApps":[],"rgOwnedPackages":[],"rgIgnoredApps":[]}""");
		Assert.IsNull(Accounts.Read(signedOut.RootElement));
	}

	[TestMethod]
	public void RulesStayInRange() {
		ClaimRules rules = new() { Limit = 99, MinReview = -4 };
		rules.Clamp();
		Assert.AreEqual(30, rules.Limit);
		Assert.AreEqual(0, rules.MinReview);

		SourceSettings sources = new() { CheckMinutes = 0, Country = "x\"" };
		sources.Clamp();
		Assert.AreEqual(10, sources.CheckMinutes);
		Assert.AreEqual("GB", sources.Country);
		sources.Country = "de";
		sources.Clamp();
		Assert.AreEqual("DE", sources.Country);
	}
}
