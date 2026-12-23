using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace ASFFreebiesPlugin.Core;

/// <summary>What an offer is, which decides the rule that applies to it.</summary>
public static class OfferKind {
	/// <summary>A paid game that is free to keep for a while.</summary>
	public const string Game = "game";

	/// <summary>Paid DLC (or a soundtrack) that is free to keep for a while.</summary>
	public const string Dlc = "dlc";

	/// <summary>A game or DLC that is always free.</summary>
	public const string AlwaysFree = "free";

	public const string Demo = "demo";
	public const string Playtest = "playtest";

	/// <summary>Added by hand; Steam's store says nothing about it.</summary>
	public const string Unknown = "unknown";
}

/// <summary>Something an account can claim on Steam for nothing.</summary>
public sealed class Offer {
	[JsonInclude]
	public string Key { get; set; } = "";

	[JsonInclude]
	public uint AppID { get; set; }

	/// <summary>The package to claim, or 0 to claim the app itself.</summary>
	[JsonInclude]
	public uint SubID { get; set; }

	[JsonInclude]
	public string Name { get; set; } = "";

	[JsonInclude]
	public string Kind { get; set; } = OfferKind.Unknown;

	/// <summary>The normal price as Steam writes it, such as £4.99; empty when it's always free.</summary>
	[JsonInclude]
	public string Price { get; set; } = "";

	/// <summary>The normal price in pence, cents and so on.</summary>
	[JsonInclude]
	public long PriceMinor { get; set; }

	/// <summary>When the offer ends (unix seconds), or 0 when Steam doesn't say.</summary>
	[JsonInclude]
	public long Ends { get; set; }

	/// <summary>The game a DLC, demo or playtest belongs to, or 0.</summary>
	[JsonInclude]
	public uint BaseAppID { get; set; }

	/// <summary>Percentage of positive reviews, or -1 without enough reviews.</summary>
	[JsonInclude]
	public int Review { get; set; } = -1;

	[JsonInclude]
	public List<uint> Tags { get; set; } = [];

	/// <summary>Steam's content descriptors: 1 some nudity, 2 violence, 3 adult only, 4 frequent nudity, 5 mature.</summary>
	[JsonInclude]
	public List<uint> Descriptors { get; set; } = [];

	[JsonInclude]
	public string Art { get; set; } = "";

	/// <summary>Where it was found: store, feed, community or added.</summary>
	[JsonInclude]
	public string Source { get; set; } = "";

	[JsonInclude]
	public long FoundAt { get; set; }

	/// <summary>Has its own place in a Steam library. DLC doesn't, and a playtest may still have to let the account in.</summary>
	internal bool IsInLibrary => (AppID != 0) && Kind is not (OfferKind.Dlc or OfferKind.Playtest) && ((Kind == OfferKind.Demo) || (BaseAppID == 0));

	internal bool IsLimited => Kind is OfferKind.Game or OfferKind.Dlc;
}

/// <summary>What to claim and when, for every bot or for one of them.</summary>
public sealed class ClaimRules {
	internal const string DefaultCollection = "Freebies";
	internal const int MaxCollectionName = 60;
	internal const int SteamLimit = 30;

	[JsonInclude]
	public bool Enabled { get; set; } = true;

	[JsonInclude]
	public bool Games { get; set; } = true;

	[JsonInclude]
	public bool Dlc { get; set; } = true;

	[JsonInclude]
	public bool AlwaysFree { get; set; }

	[JsonInclude]
	public bool Demos { get; set; }

	[JsonInclude]
	public bool Playtests { get; set; }

	[JsonInclude]
	public bool SkipAdult { get; set; } = true;

	[JsonInclude]
	public bool SkipStoreIgnored { get; set; } = true;

	[JsonInclude]
	public int MinReview { get; set; }

	[JsonInclude]
	public int Limit { get; set; } = 25;

	[JsonInclude]
	public bool WaitWhilePlaying { get; set; } = true;

	[JsonInclude]
	public bool WaitWhileFarming { get; set; }

	[JsonInclude]
	public bool Notify { get; set; } = true;

	/// <summary>Add claimed games to a collection in the account's Steam library.</summary>
	[JsonInclude]
	public bool Collect { get; set; }

	[JsonInclude]
	public string CollectionName { get; set; } = DefaultCollection;

	/// <summary>A second collection, for the claimed games that have achievements; empty for none.</summary>
	[JsonInclude]
	public string AchievementsCollection { get; set; } = "";

	internal void Clamp() {
		CollectionName = CollectionName?.Trim() ?? "";

		if (CollectionName.Length is 0 or > MaxCollectionName) {
			CollectionName = DefaultCollection;
		}

		AchievementsCollection = AchievementsCollection?.Trim() ?? "";

		if (AchievementsCollection.Length > MaxCollectionName) {
			AchievementsCollection = "";
		}

		MinReview = Math.Clamp(MinReview, 0, 100);
		Limit = Math.Clamp(Limit, 1, SteamLimit);
	}
}

/// <summary>Where to look, and how often. The same for every bot.</summary>
public sealed class SourceSettings {
	[JsonInclude]
	public bool Store { get; set; } = true;

	[JsonInclude]
	public bool Feed { get; set; } = true;

	[JsonInclude]
	public bool Community { get; set; } = true;

	[JsonInclude]
	public bool Keys { get; set; }

	[JsonInclude]
	public int CheckMinutes { get; set; } = 30;

	/// <summary>Two-letter country whose store prices and offers are read.</summary>
	[JsonInclude]
	public string Country { get; set; } = "GB";

	internal void Clamp() {
		CheckMinutes = Math.Clamp(CheckMinutes, 10, 1440);
		Country = IsCountry(Country) ? Country.ToUpperInvariant() : "GB";
	}

	private static bool IsCountry(string? text) => text is { Length: 2 } && char.IsAsciiLetter(text[0]) && char.IsAsciiLetter(text[1]);
}

/// <summary>What happened to one offer on one bot.</summary>
public sealed class Mark {
	internal const string Claimed = "claimed";
	internal const string Failed = "failed";
	internal const string Force = "force";
	internal const string Owned = "owned";
	internal const string Retry = "retry";
	internal const string Skip = "skip";

	[JsonInclude]
	public string Key { get; set; } = "";

	[JsonInclude]
	public string State { get; set; } = "";

	[JsonInclude]
	public string Reason { get; set; } = "";

	[JsonInclude]
	public long At { get; set; }

	[JsonInclude]
	public long RetryAt { get; set; }

	[JsonInclude]
	public int Tries { get; set; }

	/// <summary>Asked for by the user, which outranks the rules, also while it's being retried.</summary>
	[JsonInclude]
	public bool Forced { get; set; }
}

public sealed class BotRecord {
	[JsonInclude]
	public string Name { get; set; } = "";

	/// <summary>This bot's own rules, or null to follow the shared ones.</summary>
	[JsonInclude]
	public ClaimRules? Rules { get; set; }

	/// <summary>When claims were sent to Steam (unix seconds), for the pace.</summary>
	[JsonInclude]
	public List<long> Attempts { get; set; } = [];

	/// <summary>Set when Steam itself said its limit is reached.</summary>
	[JsonInclude]
	public long BlockedUntil { get; set; }

	[JsonInclude]
	public List<Mark> Marks { get; set; } = [];
}

public sealed class HistoryEntry {
	[JsonInclude]
	public long At { get; set; }

	[JsonInclude]
	public string Bot { get; set; } = "";

	[JsonInclude]
	public string Key { get; set; } = "";

	[JsonInclude]
	public uint AppID { get; set; }

	[JsonInclude]
	public string Name { get; set; } = "";

	[JsonInclude]
	public string Kind { get; set; } = "";

	[JsonInclude]
	public string Price { get; set; } = "";

	[JsonInclude]
	public long PriceMinor { get; set; }

	[JsonInclude]
	public string Art { get; set; } = "";

	[JsonInclude]
	public bool Success { get; set; }

	[JsonInclude]
	public string Detail { get; set; } = "";
}

/// <summary>A giveaway on another site that hands out Steam keys; only shown as a link.</summary>
public sealed class KeyGiveaway {
	[JsonInclude]
	public string Title { get; set; } = "";

	[JsonInclude]
	public string Worth { get; set; } = "";

	[JsonInclude]
	public string Url { get; set; } = "";

	[JsonInclude]
	public string Art { get; set; } = "";

	[JsonInclude]
	public string Ends { get; set; } = "";
}

public sealed class SavedSettings {
	[JsonInclude]
	public ClaimRules Rules { get; set; } = new();

	[JsonInclude]
	public SourceSettings Sources { get; set; } = new();
}

public sealed class SavedState {
	[JsonInclude]
	public List<Offer> Offers { get; set; } = [];

	[JsonInclude]
	public List<BotRecord> Bots { get; set; } = [];

	[JsonInclude]
	public List<HistoryEntry> History { get; set; } = [];

	/// <summary>Last Steam change number seen, so the feed continues where it stopped after a restart.</summary>
	[JsonInclude]
	public uint ChangeNumber { get; set; }

	/// <summary>Lines of the community list already read.</summary>
	[JsonInclude]
	public int CommunityLines { get; set; }
}
