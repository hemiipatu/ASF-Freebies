using System.Collections.Generic;
using System.Text.Json.Serialization;
using ASFFreebiesPlugin.Core;

namespace ASFFreebiesPlugin;

/// <summary>Everything the page shows apart from history and rules.</summary>
public sealed class Overview {
	[JsonInclude]
	public string Version { get; set; } = "";

	/// <summary>Where rules and history are kept, or null when they can't be saved.</summary>
	[JsonInclude]
	public string? DataFolder { get; set; }

	/// <summary>Whether ASF-ui has the menu entry, so the page can open inside it.</summary>
	[JsonInclude]
	public bool AsfUiIntegrated { get; set; }

	/// <summary>Whether ASF has a SteamOwnerID to send messages to.</summary>
	[JsonInclude]
	public bool CanNotify { get; set; }

	[JsonInclude]
	public long Now { get; init; }

	[JsonInclude]
	public long LastCheck { get; init; }

	[JsonInclude]
	public long NextCheck { get; init; }

	[JsonInclude]
	public bool Checking { get; init; }

	[JsonInclude]
	public List<string> Errors { get; init; } = [];

	[JsonInclude]
	public List<BotView> Bots { get; init; } = [];

	[JsonInclude]
	public List<OfferView> Offers { get; init; } = [];

	[JsonInclude]
	public List<KeyGiveaway> Keys { get; init; } = [];

	[JsonInclude]
	public List<TotalView> Totals { get; init; } = [];
}

public sealed class BotView {
	[JsonInclude]
	public string Name { get; init; } = "";

	[JsonInclude]
	public bool Connected { get; init; }

	[JsonInclude]
	public bool Enabled { get; init; }

	[JsonInclude]
	public bool OwnRules { get; init; }

	/// <summary>False until Steam has said what the account owns; nothing is claimed before that.</summary>
	[JsonInclude]
	public bool AccountKnown { get; init; }

	[JsonInclude]
	public int Used { get; init; }

	[JsonInclude]
	public int Limit { get; init; }

	[JsonInclude]
	public string Pause { get; init; } = "";

	[JsonInclude]
	public long PauseUntil { get; init; }

	/// <summary>Keys of the offers it will claim, next one first.</summary>
	[JsonInclude]
	public List<string> Queue { get; init; } = [];
}

public sealed class OfferView {
	[JsonInclude]
	public Offer Offer { get; init; } = new();

	[JsonInclude]
	public List<OfferBotView> Bots { get; init; } = [];
}

public sealed class OfferBotView {
	[JsonInclude]
	public string Bot { get; init; } = "";

	[JsonInclude]
	public string State { get; init; } = "";

	[JsonInclude]
	public string Reason { get; init; } = "";

	[JsonInclude]
	public long RetryAt { get; init; }
}

public sealed class TotalView {
	[JsonInclude]
	public string Bot { get; init; } = "";

	[JsonInclude]
	public int Count { get; init; }

	[JsonInclude]
	public string Worth { get; init; } = "";
}

public sealed class RulesView {
	/// <summary>True when the bot has rules of its own.</summary>
	[JsonInclude]
	public bool Own { get; init; }

	[JsonInclude]
	public ClaimRules Rules { get; init; } = new();

	[JsonInclude]
	public SourceSettings Sources { get; init; } = new();
}

public sealed class RulesRequest {
	/// <summary>The bot whose rules these are; empty for the shared rules.</summary>
	[JsonInclude]
	public string? Bot { get; init; }

	/// <summary>New rules; null with a bot makes it follow the shared rules again.</summary>
	[JsonInclude]
	public ClaimRules? Rules { get; init; }

	[JsonInclude]
	public SourceSettings? Sources { get; init; }
}

public sealed class OfferRequest {
	/// <summary>One bot, or empty for every bot.</summary>
	[JsonInclude]
	public string? Bot { get; init; }

	/// <summary>An offer's key, or for Add an AppID, sub/ID or store link.</summary>
	[JsonInclude]
	public string Key { get; init; } = "";
}
