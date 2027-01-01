using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ArchiSteamFarm.Core;
using ArchiSteamFarm.Steam;
using ASFFreebiesPlugin.Core;

namespace ASFFreebiesPlugin;

/// <summary>Looks for offers on a timer and works through each bot's queue.</summary>
internal static class Engine {
	private const int TickSeconds = 5;
	private const int ClaimGapSeconds = 10;
	private const int AccountMaxAgeSeconds = 60 * 60;
	private const int AccountRetrySeconds = 2 * 60;
	private const int FeedSeconds = 60;
	private const int FeedMost = 500;
	private const int MaxTries = 6;
	private const int HistoryMost = 2000;
	private const long Day = 24 * 60 * 60;

	// Always-free games, demos and playtests never end, so they leave the list after this
	private const long KeepOpenEnded = 14 * Day;
	private const long KeepEnded = Day;
	private const long KeepMarks = 365 * Day;

	private static readonly Lock Sync = new();
	private static readonly Dictionary<string, Runtime> Runtimes = new(StringComparer.OrdinalIgnoreCase);
	private static readonly HashSet<uint> FeedPending = [];

	private static SavedSettings Settings = new();
	private static SavedState State = new();
	private static List<KeyGiveaway> Keys = [];
	private static Timer? TickTimer;
	private static int Checking;
	private static int ReadingFeed;
	private static long NextCheck;
	private static long NextFeed;
	private static long LastCheck;
	private static bool Dirty;
	private static List<string> SourceErrors = [];

	private sealed class Runtime {
		internal AccountData? Account;
		internal long AccountAt;
		internal long AccountTriedAt;
		internal long NextClaim;
		internal int Busy;
	}

	internal static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

	internal static uint ChangeNumber {
		get {
			lock (Sync) {
				return State.ChangeNumber;
			}
		}
	}

	internal static void Start(string pluginDirectory) {
		(SavedSettings settings, SavedState state) = Storage.Open(pluginDirectory);
		settings.Rules.Clamp();
		settings.Sources.Clamp();

		foreach (BotRecord record in state.Bots) {
			record.Rules?.Clamp();
		}

		lock (Sync) {
			Settings = settings;
			State = state;
			NextCheck = Now + 20; // let bots log in first
		}

		TickTimer = new Timer(static _ => Tick(), null, TimeSpan.FromSeconds(TickSeconds), TimeSpan.FromSeconds(TickSeconds));
	}

	// ---------- the timer ----------
	private static void Tick() {
		try {
			long now = Now;
			bool check;
			bool feed;

			lock (Sync) {
				check = now >= NextCheck;
				feed = (FeedPending.Count > 0) && (now >= NextFeed);
			}

			if (check) {
				Utilities.InBackground(Check);
			} else if (feed) {
				Utilities.InBackground(ReadFeed);
			}

			if (Bot.BotsReadOnly != null) {
				foreach (Bot bot in Bot.BotsReadOnly.Values.Where(static bot => bot.IsConnectedAndLoggedOn)) {
					Utilities.InBackground(() => Work(bot));
				}
			}

			SaveIfDirty();
		} catch (Exception e) {
			ASF.ArchiLogger.LogGenericException(e);
		}
	}

	internal static void SaveIfDirty() {
		lock (Sync) {
			if (Dirty) {
				Dirty = false;
				Storage.Save(State);
			}
		}
	}

	// ---------- finding offers ----------

	/// <summary>Looks at every source now. Returns how many new offers it found, or -1 when a check is already running.</summary>
	internal static async Task<int> Check() {
		if (Interlocked.Exchange(ref Checking, 1) != 0) {
			return -1;
		}

		try {
			return await CheckCore().ConfigureAwait(false);
		} catch (Exception e) {
			ASF.ArchiLogger.LogGenericException(e);

			return 0;
		} finally {
			lock (Sync) {
				LastCheck = Now;
				NextCheck = LastCheck + (Settings.Sources.CheckMinutes * 60);
			}

			Interlocked.Exchange(ref Checking, 0);
		}
	}

	private static async Task<int> CheckCore() {
		SourceSettings sources;
		int communitySeen;
		List<uint> known;

		lock (Sync) {
			sources = Settings.Sources;
			communitySeen = State.CommunityLines;
			known = [.. State.Offers.Where(static offer => offer.AppID != 0).Select(static offer => offer.AppID)];
		}

		List<string> errors = [];
		Dictionary<uint, string> apps = [];
		List<uint> subs = [];
		int communityLines = communitySeen;

		if (sources.Store) {
			List<uint>? found = await Sources.SearchStore(sources.Country).ConfigureAwait(false);

			if (found == null) {
				errors.Add("The Steam store didn't answer");
			} else {
				foreach (uint appID in found) {
					apps[appID] = "store";
				}
			}
		}

		if (sources.Community) {
			(List<uint> Apps, List<uint> Subs, int Lines)? list = await Sources.ReadCommunity(communitySeen).ConfigureAwait(false);

			if (list == null) {
				errors.Add("The community list didn't answer");
			} else {
				foreach (uint appID in list.Value.Apps) {
					apps.TryAdd(appID, "community");
				}

				subs.AddRange(list.Value.Subs);
				communityLines = list.Value.Lines;
			}
		}

		if (sources.Keys) {
			List<KeyGiveaway>? keys = await Sources.ReadKeys().ConfigureAwait(false);

			if (keys == null) {
				errors.Add("GamerPower didn't answer");
			} else {
				Keys = keys;
			}
		} else {
			Keys = [];
		}

		// Offers already listed are asked about again, so ones that ended early or changed are noticed
		(List<Offer> Offers, HashSet<uint> Answered)? lookup = await Sources.LookUp(known.Concat(apps.Keys), subs, sources.Country).ConfigureAwait(false);
		int added = 0;

		if (lookup == null) {
			errors.Add("Steam's store lookup didn't answer");
		} else {
			lock (Sync) {
				added = Merge(lookup.Value.Offers, lookup.Value.Answered, appID => apps.TryGetValue(appID, out string? source) ? source : "community");
				State.CommunityLines = communityLines;
				Prune();
				Dirty = true;
			}
		}

		SourceErrors = errors;

		foreach (string error in errors) {
			ASF.ArchiLogger.LogGenericWarning($"{nameof(FreebiesPlugin)}: {error}, trying again at the next check");
		}

		return added;
	}

	/// <summary>Package changes from Steam's own feed; looked up a minute at a time.</summary>
	internal static void OnFeed(uint changeNumber, IEnumerable<uint> packageIDs) {
		lock (Sync) {
			if (changeNumber <= State.ChangeNumber) {
				return;
			}

			State.ChangeNumber = changeNumber;
			Dirty = true;

			if (!Settings.Sources.Feed) {
				return;
			}

			foreach (uint packageID in packageIDs) {
				FeedPending.Add(packageID);
			}
		}
	}

	private static async Task ReadFeed() {
		if (Interlocked.Exchange(ref ReadingFeed, 1) != 0) {
			return;
		}

		List<uint> batch;
		string country;

		lock (Sync) {
			batch = [.. FeedPending.Take(FeedMost)];
			NextFeed = Now + FeedSeconds;
			country = Settings.Sources.Country;
		}

		try {
			(List<Offer> Offers, HashSet<uint> Answered)? lookup = await Sources.LookUp([], batch, country).ConfigureAwait(false);

			if (lookup == null) {
				return; // still pending, so tried again
			}

			lock (Sync) {
				FeedPending.ExceptWith(batch);
				Merge(lookup.Value.Offers, lookup.Value.Answered, static _ => "feed");
			}
		} catch (Exception e) {
			ASF.ArchiLogger.LogGenericException(e);
		} finally {
			Interlocked.Exchange(ref ReadingFeed, 0);
		}
	}

	// Callers hold Sync
	private static int Merge(List<Offer> found, HashSet<uint> answered, Func<uint, string> source) {
		List<Offer> added = OfferList.Merge(State.Offers, found, answered, source, Now);

		foreach (Offer offer in added.Where(static offer => offer.IsLimited)) {
			ASF.ArchiLogger.LogGenericInfo($"{nameof(FreebiesPlugin)}: found {offer.Name} ({offer.Key}), normally {offer.Price}, free to keep{(offer.Ends != 0 ? " until " + When(offer.Ends) : "")}");
		}

		Dirty = true;

		return added.Count;
	}

	// Callers hold Sync
	private static void Prune() {
		long now = Now;
		State.Offers.RemoveAll(offer => offer.Ends != 0 ? offer.Ends < now - KeepEnded : (offer.FoundAt < now - KeepOpenEnded) && !State.Bots.Any(bot => bot.Marks.Any(mark => (mark.Key == offer.Key) && mark.Forced)));

		HashSet<string> listed = [.. State.Offers.Select(static offer => offer.Key)];

		foreach (BotRecord record in State.Bots) {
			record.Marks.RemoveAll(mark => !listed.Contains(mark.Key) && (mark.At < now - KeepMarks));
			Pace.Forget(record.Attempts, now);
		}

		if (State.History.Count > HistoryMost) {
			State.History.RemoveRange(0, State.History.Count - HistoryMost);
		}
	}

	// ---------- claiming ----------
	private static async Task Work(Bot bot) {
		Runtime runtime;

		lock (Sync) {
			runtime = RuntimeOf(bot.BotName);
		}

		if (Interlocked.Exchange(ref runtime.Busy, 1) != 0) {
			return;
		}

		try {
			await WorkCore(bot, runtime).ConfigureAwait(false);
		} catch (Exception e) {
			bot.ArchiLogger.LogGenericException(e);
		} finally {
			Interlocked.Exchange(ref runtime.Busy, 0);
		}
	}

	private static async Task WorkCore(Bot bot, Runtime runtime) {
		long now = Now;
		Offer? offer = null;

		lock (Sync) {
			if (State.Offers.Count == 0) {
				return;
			}

			if ((runtime.Account != null) && ((offer = NextFor(bot.BotName, now)) == null)) {
				return;
			}

			// The store page is only asked when there is something to decide, and at most hourly
			if ((offer == null) || (runtime.AccountAt < now - AccountMaxAgeSeconds)) {
				if (runtime.AccountTriedAt > now - AccountRetrySeconds) {
					return;
				}

				runtime.AccountTriedAt = now;
				offer = null; // read the library first
			} else {
				if ((runtime.NextClaim > now) || (PauseOf(bot, now).Text.Length > 0)) {
					return;
				}

				// Counted before sending: Steam counts refused claims too, and a crash mustn't lose the count
				runtime.NextClaim = now + ClaimGapSeconds;
				RecordOf(bot.BotName).Attempts.Add(now);
				Dirty = true;
			}
		}

		if (offer == null) {
			AccountData? account = await Accounts.Load(bot).ConfigureAwait(false);

			lock (Sync) {
				if (account != null) {
					runtime.Account = account;
					runtime.AccountAt = now;
				}
			}

			return; // decide again on the next tick, with fresh data
		}

		SaveIfDirty();

		(ClaimOutcome outcome, string detail) = await Accounts.Claim(bot, offer).ConfigureAwait(false);
		bot.ArchiLogger.LogGenericInfo($"{nameof(FreebiesPlugin)}: {offer.Name} ({offer.Key}): {outcome}{(detail.Length > 0 ? ", " + detail : "")}");
		bool notify;
		ClaimRules? collect = null;
		string country;

		lock (Sync) {
			Finish(bot.BotName, runtime, offer, outcome, detail);
			ClaimRules rules = RulesOf(bot.BotName);
			notify = rules.Notify;
			country = Settings.Sources.Country;

			if (rules.Collect && offer.IsInLibrary && (outcome == ClaimOutcome.Claimed)) {
				collect = rules;
			}
		}

		SaveIfDirty();

		// The claim is already saved, so whatever happens to the collection can't undo or repeat it
		if (collect != null) {
			string result = await Accounts.Collect(bot, offer.AppID, collect, country).ConfigureAwait(false);

			lock (Sync) {
				HistoryEntry? entry = State.History.LastOrDefault(entry => entry.Success && (entry.Key == offer.Key) && string.Equals(entry.Bot, bot.BotName, StringComparison.OrdinalIgnoreCase));

				if (entry != null) {
					entry.Detail = (entry.Detail.Length > 0 ? entry.Detail + ". " : "") + result;
					Dirty = true;
				}
			}

			SaveIfDirty();
		}

		if (notify && (outcome == ClaimOutcome.Claimed)) {
			await Accounts.Notify(bot, $"{offer.Name}{(offer.Price.Length > 0 ? $" (normally {offer.Price})" : "")} is now in {bot.BotName}'s library.{(detail.Length > 0 ? " " + detail + "." : "")}").ConfigureAwait(false);
		}
	}

	// Callers hold Sync
	private static void Finish(string botName, Runtime runtime, Offer offer, ClaimOutcome outcome, string detail) {
		long now = Now;
		BotRecord record = RecordOf(botName);
		Mark? previous = MarkOf(record, offer.Key);

		switch (outcome) {
			case ClaimOutcome.Claimed:
				SetMark(record, new Mark { Key = offer.Key, State = Mark.Claimed, Reason = detail, At = now });
				runtime.Account?.OwnedApps.Add(offer.AppID);
				AddHistory(botName, offer, true, detail);

				break;
			case ClaimOutcome.Owned:
				SetMark(record, new Mark { Key = offer.Key, State = Mark.Owned, At = now });

				break;
			case ClaimOutcome.RateLimited:
				// Nothing is lost: the offer stays queued until the window has passed
				record.BlockedUntil = now + Pace.Window + 60;

				break;
			case ClaimOutcome.Retry when (previous?.Tries ?? 0) + 1 < MaxTries:
				int tries = (previous?.Tries ?? 0) + 1;
				SetMark(record, new Mark { Key = offer.Key, State = Mark.Retry, Reason = detail, At = now, RetryAt = now + (tries * 5 * 60), Tries = tries, Forced = previous?.Forced ?? false });

				break;
			default:
				SetMark(record, new Mark { Key = offer.Key, State = Mark.Failed, Reason = detail, At = now });
				AddHistory(botName, offer, false, detail);

				break;
		}

		Dirty = true;
	}

	private static void AddHistory(string botName, Offer offer, bool success, string detail) =>
		State.History.Add(
			new HistoryEntry {
				At = Now, Bot = botName, Key = offer.Key, AppID = offer.AppID, Name = offer.Name, Kind = offer.Kind,
				Price = offer.Price, PriceMinor = offer.PriceMinor, Art = offer.Art, Success = success, Detail = detail
			}
		);

	// ---------- lookups (callers hold Sync) ----------
	private static Runtime RuntimeOf(string botName) {
		if (!Runtimes.TryGetValue(botName, out Runtime? runtime)) {
			runtime = new Runtime();
			Runtimes[botName] = runtime;
		}

		return runtime;
	}

	private static BotRecord RecordOf(string botName) {
		BotRecord? record = State.Bots.FirstOrDefault(entry => string.Equals(entry.Name, botName, StringComparison.OrdinalIgnoreCase));

		if (record == null) {
			record = new BotRecord { Name = botName };
			State.Bots.Add(record);
		}

		return record;
	}

	private static ClaimRules RulesOf(string botName) => RecordOf(botName).Rules ?? Settings.Rules;
	private static Mark? MarkOf(BotRecord record, string key) => record.Marks.FirstOrDefault(mark => mark.Key == key);

	private static void SetMark(BotRecord record, Mark mark) {
		record.Marks.RemoveAll(entry => entry.Key == mark.Key);
		record.Marks.Add(mark);
		Dirty = true;
	}

	// Playtests can have limited places, so only one bot asks for them
	private static bool PlaytestsTaken(string botName, IEnumerable<string> names) {
		string? first = names.FirstOrDefault(static name => RulesOf(name) is { Enabled: true, Playtests: true });

		return (first != null) && !string.Equals(first, botName, StringComparison.OrdinalIgnoreCase);
	}

	private static List<string> BotNames() {
		List<string> names = Bot.BotsReadOnly != null ? [.. Bot.BotsReadOnly.Keys] : [];
		names.Sort(StringComparer.OrdinalIgnoreCase);

		return names;
	}

	// Every offer with what the bot thinks of it, looking up what they all share only once
	private static IEnumerable<(Offer Offer, Mark? Mark, Decision Decision)> DecisionsFor(string botName, IEnumerable<string> names, long now) {
		BotRecord record = RecordOf(botName);
		ClaimRules rules = RulesOf(botName);
		AccountData? account = RuntimeOf(botName).Account;
		bool playtestsTaken = PlaytestsTaken(botName, names);

		foreach (Offer offer in State.Offers) {
			Mark? mark = MarkOf(record, offer.Key);

			yield return (offer, mark, Decisions.Decide(offer, rules, mark, account, playtestsTaken, now));
		}
	}

	private static List<(Offer Offer, Mark? Mark)> QueueOf(IEnumerable<(Offer Offer, Mark? Mark, Decision Decision)> decisions) {
		List<(Offer Offer, Mark? Mark)> queue = [.. decisions.Where(static entry => entry.Decision.State == Decision.Queued).Select(static entry => (entry.Offer, entry.Mark))];
		queue.Sort(Decisions.Compare);

		return queue;
	}

	private static Offer? NextFor(string botName, long now) {
		foreach ((Offer offer, Mark? mark) in QueueOf(DecisionsFor(botName, BotNames(), now))) {
			if ((mark == null) || (mark.RetryAt <= now)) {
				return offer;
			}
		}

		return null;
	}

	private static (string Text, long Until) PauseOf(Bot bot, long now) {
		if (!bot.IsConnectedAndLoggedOn) {
			return ("Offline", 0);
		}

		ClaimRules rules = RulesOf(bot.BotName);

		if (rules.WaitWhilePlaying && !bot.IsPlayingPossible) {
			return ("Waiting: the account is in use", 0);
		}

		if (rules.WaitWhileFarming && bot.CardsFarmer.NowFarming) {
			return ("Waiting: farming cards", 0);
		}

		BotRecord record = RecordOf(bot.BotName);
		long next = Pace.NextAt(record.Attempts, record.BlockedUntil, rules.Limit, now);

		return next > now ? (record.BlockedUntil > now ? "Waiting: Steam's limit is reached" : "Waiting: your limit is reached", next) : ("", 0);
	}

	// ---------- for the page and commands ----------
	internal static Overview GetOverview() {
		lock (Sync) {
			long now = Now;
			List<BotView> bots = [];
			List<string> names = BotNames();
			Dictionary<Offer, List<OfferBotView>> decided = State.Offers.ToDictionary(static offer => offer, static _ => new List<OfferBotView>());

			foreach (string name in names) {
				Bot bot = Bot.BotsReadOnly![name];
				BotRecord record = RecordOf(name);
				List<(Offer Offer, Mark? Mark, Decision Decision)> decisions = [.. DecisionsFor(name, names, now)];
				ClaimRules rules = RulesOf(name);
				(string pause, long until) = PauseOf(bot, now);

				bots.Add(
					new BotView {
						Name = name, Connected = bot.IsConnectedAndLoggedOn, Enabled = rules.Enabled, OwnRules = record.Rules != null,
						Used = Pace.Used(record.Attempts, now), Limit = rules.Limit, Pause = pause, PauseUntil = until,
						AccountKnown = RuntimeOf(name).Account != null, Queue = [.. QueueOf(decisions).Select(static entry => entry.Offer.Key)]
					}
				);

				foreach ((Offer offer, Mark? mark, Decision decision) in decisions) {
					decided[offer].Add(new OfferBotView { Bot = name, State = decision.State, Reason = decision.Reason, RetryAt = mark?.State == Mark.Retry ? mark.RetryAt : 0 });
				}
			}

			List<OfferView> offers = [.. State.Offers.OrderBy(static offer => offer.Ends == 0 ? long.MaxValue : offer.Ends).ThenByDescending(static offer => offer.FoundAt).Select(offer => new OfferView { Offer = offer, Bots = decided[offer] })];

			return new Overview {
				Now = now, LastCheck = LastCheck, NextCheck = NextCheck, Checking = Volatile.Read(ref Checking) != 0, Errors = SourceErrors,
				Bots = bots, Offers = offers, Keys = Keys, Totals = TotalsFor(names)
			};
		}
	}

	// Callers hold Sync. The first entry, without a name, is for every bot together.
	private static List<TotalView> TotalsFor(List<string> names) {
		List<HistoryEntry> kept = [.. State.History.Where(static entry => entry.Success && entry.Kind is OfferKind.Game or OfferKind.Dlc)];
		string sample = kept.Count > 0 ? kept[kept.Count - 1].Price : "";
		List<TotalView> totals = [Total("", kept)];

		foreach (string name in names) {
			totals.Add(Total(name, [.. kept.Where(entry => string.Equals(entry.Bot, name, StringComparison.OrdinalIgnoreCase))]));
		}

		return totals;

		TotalView Total(string bot, List<HistoryEntry> entries) => new() { Bot = bot, Count = entries.Count, Worth = entries.Count > 0 ? Parsing.Total(entries.Select(static entry => (entry.Price, entry.PriceMinor)), sample) : "" };
	}

	internal static List<HistoryEntry> GetHistory(string? botName, int most) {
		lock (Sync) {
			List<HistoryEntry> result = [];

			for (int i = State.History.Count - 1; (i >= 0) && (result.Count < most); i--) {
				if (string.IsNullOrEmpty(botName) || string.Equals(State.History[i].Bot, botName, StringComparison.OrdinalIgnoreCase)) {
					result.Add(State.History[i]);
				}
			}

			return result;
		}
	}

	internal static (ClaimRules Rules, bool Own, SourceSettings Sources) GetRules(string? botName) {
		lock (Sync) {
			ClaimRules? own = string.IsNullOrEmpty(botName) ? null : RecordOf(botName).Rules;

			return (own ?? Settings.Rules, own != null, Settings.Sources);
		}
	}

	/// <summary>Saves the shared rules, or one bot's own; null rules make the bot follow the shared ones again.</summary>
	internal static void SetRules(string? botName, ClaimRules? rules) {
		rules?.Clamp();

		lock (Sync) {
			if (!string.IsNullOrEmpty(botName)) {
				RecordOf(botName).Rules = rules;
				Dirty = true;
			} else if (rules != null) {
				Settings.Rules = rules;
				Storage.Save(Settings);
			}
		}

		SaveIfDirty();
	}

	internal static void SetSources(SourceSettings sources) {
		sources.Clamp();

		lock (Sync) {
			Settings.Sources = sources;
			Storage.Save(Settings);

			// A shorter interval, or a source just switched on, shows its effect soon
			NextCheck = Math.Min(NextCheck, Now + 5);
		}
	}

	/// <summary>Puts an offer at the front of a bot's queue, whatever the rules say. Returns an error, or null.</summary>
	internal static string? Force(string botName, string key) {
		lock (Sync) {
			Offer? offer = FindOffer(key);

			if (offer == null) {
				return $"{key} isn't in the list; add it by its ID instead.";
			}

			long now = Now;
			BotRecord record = RecordOf(botName);
			Decision decision = Decisions.Decide(offer, RulesOf(botName), null, RuntimeOf(botName).Account, false, now);
			Mark? mark = MarkOf(record, offer.Key);

			if (mark?.State is Mark.Claimed or Mark.Owned || (decision.State == Decision.Owned)) {
				return $"{offer.Name} is already in {botName}'s library.";
			}

			if (decision.State == Decision.Ended) {
				return $"{offer.Name}: the offer has ended.";
			}

			SetMark(record, new Mark { Key = offer.Key, State = Mark.Force, At = now, Forced = true });
		}

		SaveIfDirty();

		return null;
	}

	/// <summary>Leaves an offer out for a bot until it's asked for again. Returns an error, or null.</summary>
	internal static string? Skip(string botName, string key) {
		lock (Sync) {
			Offer? offer = FindOffer(key);

			if (offer == null) {
				return $"{key} isn't in the list.";
			}

			BotRecord record = RecordOf(botName);

			if (MarkOf(record, offer.Key)?.State is Mark.Claimed or Mark.Owned) {
				return $"{offer.Name} is already in {botName}'s library.";
			}

			SetMark(record, new Mark { Key = offer.Key, State = Mark.Skip, At = Now });
		}

		SaveIfDirty();

		return null;
	}

	/// <summary>Adds an app or package by its ID and queues it for the bots. Returns what happened, for the user.</summary>
	internal static async Task<(bool Success, string Message)> Add(IReadOnlyList<string> botNames, string text) {
		if (botNames.Count == 0) {
			return (false, "There are no bots.");
		}

		if (!Parsing.TryLicence(text, out bool isSub, out uint id)) {
			return (false, $"\"{text}\" isn't an AppID, sub/ID or Steam store link.");
		}

		string country;

		lock (Sync) {
			country = Settings.Sources.Country;
		}

		(List<Offer> Offers, HashSet<uint> Answered)? lookup = await Sources.LookUp(isSub ? [] : [id], isSub ? [id] : [], country).ConfigureAwait(false);

		if (lookup == null) {
			return (false, "Steam's store didn't answer, try again.");
		}

		// A package's offer is found through its app, which may be on offer through another package
		Offer? offer = lookup.Value.Offers.FirstOrDefault(found => !isSub || (found.SubID == id));

		if (offer == null) {
			if (!isSub) {
				return (false, $"App {id.ToString(CultureInfo.InvariantCulture)} isn't free to claim right now.");
			}

			// The store hides some free packages, so let Steam decide when the bot claims it
			offer = new Offer { Key = StoreItems.SubKey(id), SubID = id, Name = "Package " + id.ToString(CultureInfo.InvariantCulture) };
		}

		lock (Sync) {
			Merge([offer], [], static _ => "added");
		}

		List<string> errors = [.. botNames.Select(botName => Force(botName, offer.Key)).OfType<string>()];

		if (errors.Count == botNames.Count) {
			return (false, string.Join(' ', errors));
		}

		return (true, $"{offer.Name} is queued{(errors.Count > 0 ? ". " + string.Join(' ', errors) : ".")}");
	}

	// Accepts "app/123", "sub/123", "123" or a store link; a bare number finds any offer for that app
	private static Offer? FindOffer(string key) {
		Offer? exact = State.Offers.FirstOrDefault(offer => offer.Key == key);

		if ((exact != null) || !Parsing.TryLicence(key, out bool isSub, out uint id)) {
			return exact;
		}

		return State.Offers.FirstOrDefault(offer => isSub ? offer.SubID == id : offer.AppID == id);
	}

	internal static string When(long unix) => DateTimeOffset.FromUnixTimeSeconds(unix).ToLocalTime().ToString("d MMMM yyyy HH:mm", CultureInfo.InvariantCulture);
}
