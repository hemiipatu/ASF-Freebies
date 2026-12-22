using System;
using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using ArchiSteamFarm.Core;
using ArchiSteamFarm.IPC.Controllers.Api;
using ArchiSteamFarm.IPC.Responses;
using ArchiSteamFarm.Steam;
using ASFFreebiesPlugin.Core;
using Microsoft.AspNetCore.Mvc;

namespace ASFFreebiesPlugin.Api;

/// <summary>Backend for the Freebies page (served at /Freebies). Lives under /Api so ASF's IPC password protection applies.</summary>
[Route("Api/Freebies")]
public sealed class FreebiesController : ArchiController {
	private const int HistoryMost = 500;

	/// <summary>Offers, and what each bot does with them.</summary>
	[HttpGet]
	[ProducesResponseType<GenericResponse<Overview>>((int) HttpStatusCode.OK)]
	public ActionResult<GenericResponse> OverviewGet() {
		Overview overview = Engine.GetOverview();
		overview.Version = typeof(FreebiesController).Assembly.GetName().Version?.ToString() ?? "";
		overview.AsfUiIntegrated = AsfUiMenu.Integrated;
		overview.DataFolder = Storage.Folder;
		overview.CanNotify = ASF.GlobalConfig is { SteamOwnerID: not 0 };

		return Ok(new GenericResponse<Overview>(overview));
	}

	/// <summary>What was claimed, newest first.</summary>
	[HttpGet("History")]
	[ProducesResponseType<GenericResponse<List<HistoryEntry>>>((int) HttpStatusCode.OK)]
	public ActionResult<GenericResponse> HistoryGet([FromQuery] string? bot = null) => Ok(new GenericResponse<List<HistoryEntry>>(Engine.GetHistory(bot, HistoryMost)));

	/// <summary>The shared rules, or those a bot follows.</summary>
	[HttpGet("Rules")]
	[ProducesResponseType<GenericResponse<RulesView>>((int) HttpStatusCode.OK)]
	[ProducesResponseType<GenericResponse>((int) HttpStatusCode.BadRequest)]
	public ActionResult<GenericResponse> RulesGet([FromQuery] string? bot = null) {
		if (!string.IsNullOrEmpty(bot) && !IsBot(bot)) {
			return UnknownBot(bot);
		}

		(ClaimRules rules, bool own, SourceSettings sources) = Engine.GetRules(bot);

		return Ok(new GenericResponse<RulesView>(new RulesView { Own = own, Rules = rules, Sources = sources }));
	}

	/// <summary>Saves the shared rules, one bot's own rules, or where to look.</summary>
	[HttpPost("Rules")]
	[ProducesResponseType<GenericResponse<RulesView>>((int) HttpStatusCode.OK)]
	[ProducesResponseType<GenericResponse>((int) HttpStatusCode.BadRequest)]
	public ActionResult<GenericResponse> RulesPost([FromBody] RulesRequest request) {
		ArgumentNullException.ThrowIfNull(request);

		if (!string.IsNullOrEmpty(request.Bot) && !IsBot(request.Bot)) {
			return UnknownBot(request.Bot);
		}

		if (!string.IsNullOrEmpty(request.Bot) || (request.Rules != null)) {
			Engine.SetRules(request.Bot, request.Rules);
		}

		if (request.Sources != null) {
			Engine.SetSources(request.Sources);
		}

		return RulesGet(request.Bot);
	}

	/// <summary>Looks for new offers now.</summary>
	[HttpPost("Check")]
	[ProducesResponseType<GenericResponse>((int) HttpStatusCode.OK)]
	public async Task<ActionResult<GenericResponse>> CheckPost() {
		int added = await Engine.Check().ConfigureAwait(false);

		return Ok(
			new GenericResponse(
				true, added switch {
					< 0 => "A check is already running.",
					0 => "Checked: nothing new.",
					1 => "Checked: 1 new offer.",
					_ => $"Checked: {added} new offers."
				}
			)
		);
	}

	/// <summary>Puts an offer at the front of the queue, whatever the rules say.</summary>
	[HttpPost("Claim")]
	[ProducesResponseType<GenericResponse>((int) HttpStatusCode.OK)]
	[ProducesResponseType<GenericResponse>((int) HttpStatusCode.BadRequest)]
	public ActionResult<GenericResponse> ClaimPost([FromBody] OfferRequest request) => ForBots(request, Engine.Force, "Queued first.");

	/// <summary>Leaves an offer out.</summary>
	[HttpPost("Skip")]
	[ProducesResponseType<GenericResponse>((int) HttpStatusCode.OK)]
	[ProducesResponseType<GenericResponse>((int) HttpStatusCode.BadRequest)]
	public ActionResult<GenericResponse> SkipPost([FromBody] OfferRequest request) => ForBots(request, Engine.Skip, "Skipped.");

	/// <summary>Adds a free app or package by AppID, sub/ID or store link, and queues it.</summary>
	[HttpPost("Add")]
	[ProducesResponseType<GenericResponse>((int) HttpStatusCode.OK)]
	[ProducesResponseType<GenericResponse>((int) HttpStatusCode.BadRequest)]
	public async Task<ActionResult<GenericResponse>> AddPost([FromBody] OfferRequest request) {
		ArgumentNullException.ThrowIfNull(request);

		if (!string.IsNullOrEmpty(request.Bot) && !IsBot(request.Bot)) {
			return UnknownBot(request.Bot);
		}

		(bool success, string message) = await Engine.Add(Targets(request.Bot), request.Key).ConfigureAwait(false);

		return success ? Ok(new GenericResponse(true, message)) : BadRequest(new GenericResponse(false, message));
	}

	private ActionResult<GenericResponse> ForBots(OfferRequest request, Func<string, string, string?> change, string done) {
		ArgumentNullException.ThrowIfNull(request);

		if (!string.IsNullOrEmpty(request.Bot) && !IsBot(request.Bot)) {
			return UnknownBot(request.Bot);
		}

		List<string> targets = Targets(request.Bot);
		List<string> errors = [];

		foreach (string name in targets) {
			string? error = change(name, request.Key);

			if (error != null) {
				errors.Add(error);
			}
		}

		// With several bots, some may already have it; that's only an error when none was left to change
		return errors.Count < targets.Count ? Ok(new GenericResponse(true, done)) : BadRequest(new GenericResponse(false, errors.Count > 0 ? errors[0] : "There are no bots."));
	}

	private static List<string> Targets(string? botName) => !string.IsNullOrEmpty(botName) ? [botName] : Bot.BotsReadOnly != null ? [.. Bot.BotsReadOnly.Keys] : [];
	private static bool IsBot(string botName) => Bot.BotsReadOnly?.ContainsKey(botName) == true;
	private ActionResult<GenericResponse> UnknownBot(string botName) => BadRequest(new GenericResponse(false, $"There is no bot named {botName}."));
}
