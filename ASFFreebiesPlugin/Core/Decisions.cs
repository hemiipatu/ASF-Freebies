using System;
using System.Collections.Generic;
using System.Linq;
using SteamKit2;

namespace ASFFreebiesPlugin.Core;

/// <summary>What the plugin knows about a bot's account. Null until Steam has told us.</summary>
internal sealed class AccountData {
	internal HashSet<uint> OwnedApps { get; init; } = [];
	internal HashSet<uint> OwnedSubs { get; init; } = [];
	internal HashSet<uint> IgnoredApps { get; init; } = [];
	internal HashSet<uint> IgnoredTags { get; init; } = [];
	internal HashSet<uint> IgnoredDescriptors { get; init; } = [];
}

internal readonly record struct Decision(string State, string Reason) {
	internal const string Claimed = "claimed";
	internal const string Ended = "ended";
	internal const string Failed = "failed";
	internal const string Owned = "owned";
	internal const string Queued = "queued";
	internal const string Skipped = "skipped";
}

internal static class Decisions {
	/// <summary>Whether a bot should claim an offer, and if not, the reason shown to the user.</summary>
	internal static Decision Decide(Offer offer, ClaimRules rules, Mark? mark, AccountData? account, bool playtestsTaken, long now) {
		switch (mark?.State) {
			case Mark.Claimed:
				return new Decision(Decision.Claimed, "");
			case Mark.Owned:
				return new Decision(Decision.Owned, "Already in the library");
			case Mark.Failed:
				return new Decision(Decision.Failed, mark.Reason);
			case Mark.Skip:
				return new Decision(Decision.Skipped, "You skipped it");
		}

		// A free-to-play app stays claimable when only its package is unknown, so apps are checked for every offer
		if ((account != null) && (account.OwnedApps.Contains(offer.AppID) || ((offer.SubID != 0) && account.OwnedSubs.Contains(offer.SubID)))) {
			return new Decision(Decision.Owned, "Already in the library");
		}

		if ((offer.Ends != 0) && (offer.Ends <= now)) {
			return new Decision(Decision.Ended, "The offer has ended");
		}

		if (mark is { Forced: true }) {
			return new Decision(Decision.Queued, "You asked for it");
		}

		string? reason = SkipReason(offer, rules, account, playtestsTaken);

		return reason != null ? new Decision(Decision.Skipped, reason) : new Decision(Decision.Queued, "");
	}

	private static string? SkipReason(Offer offer, ClaimRules rules, AccountData? account, bool playtestsTaken) {
		if (!rules.Enabled) {
			return "Automatic claiming is off";
		}

		switch (offer.Kind) {
			case OfferKind.Game when !rules.Games:
				return "Your rules leave out games";
			case OfferKind.Dlc when !rules.Dlc:
				return "Your rules leave out DLC";
			case OfferKind.AlwaysFree when !rules.AlwaysFree:
				return "Your rules leave out always-free games";
			case OfferKind.Demo when !rules.Demos:
				return "Your rules leave out demos";
			case OfferKind.Playtest when !rules.Playtests:
				return "Your rules leave out playtests";
			case OfferKind.Playtest when playtestsTaken:
				return "Another bot joins playtests";
			case OfferKind.Unknown:
				return "Steam's store doesn't describe it";
		}

		// Demos and playtests stand on their own; DLC (paid or always free) needs its game
		if ((offer.BaseAppID != 0) && (offer.Kind is OfferKind.Dlc or OfferKind.AlwaysFree) && (account != null) && !account.OwnedApps.Contains(offer.BaseAppID)) {
			return "The base game isn't in the library";
		}

		if (rules.SkipAdult && (offer.Descriptors.Contains(3) || offer.Descriptors.Contains(4))) {
			return "Adult-only content";
		}

		if ((rules.MinReview > 0) && (offer.Review >= 0) && (offer.Review < rules.MinReview)) {
			return $"Only {offer.Review}% positive reviews";
		}

		if (rules.SkipStoreIgnored && (account != null)) {
			if (account.IgnoredApps.Contains(offer.AppID)) {
				return "Ignored on the Steam store";
			}

			if (Overlaps(offer.Tags, account.IgnoredTags)) {
				return "Has a tag you ignore on the Steam store";
			}

			if (Overlaps(offer.Descriptors, account.IgnoredDescriptors)) {
				return "Has content you hide on the Steam store";
			}
		}

		return null;
	}

	private static bool Overlaps(List<uint> values, HashSet<uint> ignored) {
		foreach (uint value in values) {
			if (ignored.Contains(value)) {
				return true;
			}
		}

		return false;
	}

	/// <summary>Claim order: what the user asked for first, then whatever ends soonest; offers without an end last.</summary>
	internal static int Compare((Offer Offer, Mark? Mark) left, (Offer Offer, Mark? Mark) right) {
		bool leftForced = left.Mark is { Forced: true };
		bool rightForced = right.Mark is { Forced: true };

		if (leftForced != rightForced) {
			return leftForced ? -1 : 1;
		}

		long leftEnds = left.Offer.Ends == 0 ? long.MaxValue : left.Offer.Ends;
		long rightEnds = right.Offer.Ends == 0 ? long.MaxValue : right.Offer.Ends;
		int byEnd = leftEnds.CompareTo(rightEnds);

		return byEnd != 0 ? byEnd : string.CompareOrdinal(left.Offer.Key, right.Offer.Key);
	}
}

/// <summary>Keeps claims under Steam's limit of about 30 in 90 minutes.</summary>
internal static class Pace {
	internal const long Window = 90 * 60;

	// Steam's clock and ours don't start at the same moment
	private const long Margin = 60;

	internal static void Forget(List<long> attempts, long now) => attempts.RemoveAll(at => at <= now - Window - Margin);

	internal static int Used(List<long> attempts, long now) {
		int used = 0;

		foreach (long at in attempts) {
			if (at > now - Window - Margin) {
				used++;
			}
		}

		return used;
	}

	/// <summary>When the next claim may be sent (unix seconds), or 0 for now.</summary>
	internal static long NextAt(List<long> attempts, long blockedUntil, int limit, long now) {
		List<long> recent = [.. attempts.Where(at => at > now - Window - Margin)];
		long next = blockedUntil > now ? blockedUntil : 0;

		if (recent.Count >= limit) {
			recent.Sort();
			next = Math.Max(next, recent[recent.Count - limit] + Window + Margin);
		}

		return next;
	}
}

internal enum ClaimOutcome {
	Claimed,
	Owned,
	RateLimited,
	Retry,
	Failed
}

/// <summary>Turns Steam's answers into an outcome and words for the user.</summary>
internal static class Answers {
	internal static (ClaimOutcome Outcome, string Detail) ForSub(EResult result, EPurchaseResultDetail detail) => detail switch {
		EPurchaseResultDetail.AlreadyPurchased => (ClaimOutcome.Owned, "Already in the library"),
		EPurchaseResultDetail.RateLimited => (ClaimOutcome.RateLimited, "Steam's claim limit is reached"),
		EPurchaseResultDetail.Timeout => (ClaimOutcome.Retry, "Steam didn't answer"),
		EPurchaseResultDetail.RestrictedCountry => (ClaimOutcome.Failed, "Not available in this account's country"),
		EPurchaseResultDetail.DoesNotOwnRequiredApp => (ClaimOutcome.Failed, "Steam says the base game isn't in the library"),
		EPurchaseResultDetail.AccountLocked => (ClaimOutcome.Failed, "Steam says the account is locked"),
		EPurchaseResultDetail.InvalidPackage => (ClaimOutcome.Failed, "Steam says this offer isn't available"),
		EPurchaseResultDetail.NoDetail when result == EResult.OK => (ClaimOutcome.Claimed, ""),
		_ => ForResult(result, $"{result}/{detail}")
	};

	internal static (ClaimOutcome Outcome, string Detail) ForApp(EResult result, int grantedApps, int grantedPackages) {
		if (result != EResult.OK) {
			return ForResult(result, result.ToString());
		}

		if (grantedPackages > 0) {
			return (ClaimOutcome.Claimed, "");
		}

		// Steam names the app but grants no package when the account already has it
		return grantedApps > 0 ? (ClaimOutcome.Owned, "Already in the library") : (ClaimOutcome.Failed, "Steam didn't add it, often because of the account's country");
	}

	private static (ClaimOutcome Outcome, string Detail) ForResult(EResult result, string text) => result switch {
		EResult.AlreadyOwned => (ClaimOutcome.Owned, "Already in the library"),
		EResult.RateLimitExceeded => (ClaimOutcome.RateLimited, "Steam's claim limit is reached"),
		EResult.Timeout or EResult.ServiceUnavailable or EResult.Busy or EResult.NoConnection or EResult.TryAnotherCM => (ClaimOutcome.Retry, "Steam didn't answer"),
		_ => (ClaimOutcome.Failed, $"Steam refused it ({text})")
	};
}
