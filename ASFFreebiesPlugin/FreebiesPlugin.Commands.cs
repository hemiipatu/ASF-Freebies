using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ArchiSteamFarm.Steam;
using ArchiSteamFarm.Steam.Interaction;
using ASFFreebiesPlugin.Core;

namespace ASFFreebiesPlugin;

internal sealed partial class FreebiesPlugin {
	private const int HistoryDefault = 10;
	private const int HistoryMost = 50;

	public async Task<string?> OnBotCommand(Bot bot, EBotUserAccess access, string message, string[] args, ulong steamID = 0, CancellationToken cancellationToken = default) {
		ArgumentNullException.ThrowIfNull(bot);
		ArgumentNullException.ThrowIfNull(args);

		try {
			return await HandleCommand(bot, access, args, steamID).ConfigureAwait(false);
		} catch (Exception e) {
			// If any plugin throws, ASF drops every plugin's reply and answers "Unknown command!", so never let exceptions escape
			bot.ArchiLogger.LogGenericException(e);

			return bot.Commands.FormatBotResponse($"{Name} error: {e.GetType().Name}: {e.Message}");
		}
	}

	private async Task<string?> HandleCommand(Bot bot, EBotUserAccess access, string[] args, ulong steamID) {
		if (args.Length == 0) {
			return null;
		}

		string command = args[0].ToUpperInvariant();

		switch (command) {
			case "FREEHELP":
				return access >= EBotUserAccess.FamilySharing ? bot.Commands.FormatBotResponse(Help()) : null;
			case "FREECHECK":
				return access >= EBotUserAccess.Master ? bot.Commands.FormatBotResponse(await CheckNow().ConfigureAwait(false)) : null;
			case "FREELIST":
			case "FREEQUEUE":
				return args.Length <= 2 ? await ForBots(bot, access, steamID, args.Length == 2 ? args[1] : null, target => Task.FromResult(command == "FREELIST" ? List(target) : Queue(target))).ConfigureAwait(false) : Usage(bot, access, $"{args[0]} [Bots]");
			case "FREEHISTORY":
				return await History(bot, access, args, steamID).ConfigureAwait(false);
			case "FREEADD":
			case "FREECLAIM":
			case "FREESKIP":
				if (args.Length is not (2 or 3)) {
					return Usage(bot, access, $"{args[0]} [Bots] <ID[,ID...]>");
				}

				List<string> keys = [.. args[args.Length - 1].Split(',', StringSplitOptions.RemoveEmptyEntries)];

				return await ForBots(bot, access, steamID, args.Length == 3 ? args[1] : null, target => Change(command, target, keys)).ConfigureAwait(false);
			default:
				return null;
		}
	}

	private string Help() => string.Join(
		Environment.NewLine,
		// An array: ASF's trimmed build lacks what the compiler uses to pass this many loose arguments
		(string[]) [
			$"{Name} {Version}",
			"freelist [Bots] - offers that are free now, and what happens to each",
			"freequeue [Bots] - what will be claimed, and when",
			"freeclaim [Bots] <IDs> - claim listed offers first, whatever the rules say",
			"freeadd [Bots] <IDs> - add free games by AppID, sub/ID or store link",
			"freeskip [Bots] <IDs> - leave listed offers out",
			"freehistory [Bots] [Count] - what was claimed",
			"freecheck - look for new offers now",
			$"Rules are on the web page, {WebPath}"
		]
	);

	private static string? Usage(Bot bot, EBotUserAccess access, string usage) => access >= EBotUserAccess.Master ? bot.Commands.FormatBotResponse($"Usage: {usage}") : null;

	/// <summary>Runs a command for the bots named, or for the bot that received it, checking access to each.</summary>
	private static async Task<string?> ForBots(Bot bot, EBotUserAccess access, ulong steamID, string? botNames, Func<Bot, Task<string>> run) {
		if (botNames == null) {
			return access >= EBotUserAccess.Master ? bot.Commands.FormatBotResponse(await run(bot).ConfigureAwait(false)) : null;
		}

		HashSet<Bot>? bots = Bot.GetBots(botNames);

		if ((bots == null) || (bots.Count == 0)) {
			return access >= EBotUserAccess.Owner ? Commands.FormatStaticResponse($"Couldn't find any bot named {botNames}.") : null;
		}

		List<string> responses = [];

		foreach (Bot target in bots) {
			if (Commands.GetProxyAccess(target, access, steamID) >= EBotUserAccess.Master) {
				responses.Add(target.Commands.FormatBotResponse(await run(target).ConfigureAwait(false)));
			}
		}

		return responses.Count > 0 ? string.Join(Environment.NewLine, responses) : null;
	}

	private static async Task<string> CheckNow() {
		int added = await Engine.Check().ConfigureAwait(false);

		return added switch {
			< 0 => "A check is already running.",
			0 => "Checked: nothing new.",
			_ => $"Checked: {added.ToString(CultureInfo.InvariantCulture)} new."
		};
	}

	private static string List(Bot bot) {
		StringBuilder text = new();

		foreach (OfferView view in Engine.GetOverview().Offers) {
			OfferBotView? own = view.Bots.FirstOrDefault(entry => entry.Bot == bot.BotName);

			// Always-free games the rules leave out would bury the giveaways; the page lists them
			if ((own == null) || (own.State == Decision.Ended) || (own.State == Decision.Skipped && !view.Offer.IsLimited)) {
				continue;
			}

			Offer offer = view.Offer;
			text.AppendLine().Append(offer.Key).Append(' ').Append(offer.Name);

			if (offer.Price.Length > 0) {
				text.Append(" (").Append(offer.Price).Append(')');
			}

			if (offer.Ends != 0) {
				text.Append(", ends ").Append(Engine.When(offer.Ends));
			}

			text.Append(": ").Append(own.State);

			if ((own.Reason.Length > 0) && own.State is not Decision.Owned) {
				text.Append(" - ").Append(own.Reason);
			}
		}

		return text.Length > 0 ? "Free now:" + text : "Nothing to claim right now.";
	}

	private static string Queue(Bot bot) {
		Overview overview = Engine.GetOverview();
		BotView? view = overview.Bots.FirstOrDefault(entry => entry.Name == bot.BotName);

		if ((view == null) || (view.Queue.Count == 0)) {
			return "Nothing is queued.";
		}

		StringBuilder text = new();
		text.Append(view.Used.ToString(CultureInfo.InvariantCulture)).Append(" of ").Append(view.Limit.ToString(CultureInfo.InvariantCulture)).Append(" claims used in the last 90 minutes.");

		if (view.Pause.Length > 0) {
			text.Append(' ').Append(view.Pause);

			if (view.PauseUntil != 0) {
				text.Append(" until ").Append(Engine.When(view.PauseUntil));
			}

			text.Append('.');
		}

		for (int i = 0; i < view.Queue.Count; i++) {
			string key = view.Queue[i];
			OfferView? offer = overview.Offers.FirstOrDefault(entry => entry.Offer.Key == key);
			text.AppendLine().Append((i + 1).ToString(CultureInfo.InvariantCulture)).Append(". ").Append(offer?.Offer.Name ?? key).Append(" (").Append(key).Append(')');
		}

		return text.ToString();
	}

	private static async Task<string?> History(Bot bot, EBotUserAccess access, string[] args, ulong steamID) {
		int count = HistoryDefault;
		string? botNames = null;

		// freehistory 20, freehistory Alpha and freehistory Alpha 20 all work; a bot named like a number needs a count after it
		if (args.Length == 2) {
			if (!TryCount(args[1], out count)) {
				count = HistoryDefault;
				botNames = args[1];
			}
		} else if (args.Length == 3) {
			botNames = args[1];

			if (!TryCount(args[2], out count)) {
				return Usage(bot, access, $"{args[0]} [Bots] [Count]");
			}
		} else if (args.Length > 3) {
			return Usage(bot, access, $"{args[0]} [Bots] [Count]");
		}

		return await ForBots(bot, access, steamID, botNames, target => Task.FromResult(HistoryOf(target, count))).ConfigureAwait(false);
	}

	private static bool TryCount(string text, out int count) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out count) && count is > 0 and <= HistoryMost;

	private static string HistoryOf(Bot bot, int count) {
		List<HistoryEntry> entries = Engine.GetHistory(bot.BotName, count);

		if (entries.Count == 0) {
			return "Nothing claimed yet.";
		}

		StringBuilder text = new("Latest first:");

		foreach (HistoryEntry entry in entries) {
			text.AppendLine().Append(Engine.When(entry.At)).Append(": ").Append(entry.Name);

			if (entry.Price.Length > 0) {
				text.Append(" (").Append(entry.Price).Append(')');
			}

			text.Append(entry.Success ? " claimed" : " failed");

			if (entry.Detail.Length > 0) {
				text.Append(" - ").Append(entry.Detail);
			}
		}

		return text.ToString();
	}

	private static async Task<string> Change(string command, Bot bot, List<string> keys) {
		List<string> results = [];

		foreach (string key in keys) {
			switch (command) {
				case "FREEADD":
					results.Add((await Engine.Add([bot.BotName], key).ConfigureAwait(false)).Message);

					break;
				case "FREECLAIM":
					results.Add(Engine.Force(bot.BotName, key) ?? $"{key} is at the front of the queue.");

					break;
				default:
					results.Add(Engine.Skip(bot.BotName, key) ?? $"{key} is skipped.");

					break;
			}
		}

		return string.Join(Environment.NewLine, results);
	}
}
