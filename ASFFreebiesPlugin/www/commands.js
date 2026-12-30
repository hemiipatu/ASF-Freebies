"use strict";

// ASF-ui's Commands page, for ASF-Freebies' own commands: a list of matches under the input. Loaded by asf-ui-menu.js, which hands
// over the page's component. Other commands are completed by ASF-ui alone.
(() => {
	// ASF-ui builds its command list from the wiki's Commands table; "command" holds the name and parameters as in the wiki.
	// A parameter ending in "s" takes a list separated by commas.
	const COMMANDS = [
		{ command: "freehelp", access: "FamilySharing", description: "Lists ASF-Freebies' commands." },
		{ command: "freelist [Bots]", access: "Master", description: "Lists offers that are free now and what happens to each for the given bot instances." },
		{ command: "freequeue [Bots]", access: "Master", description: "Shows what the given bot instances will claim, and whether they are waiting." },
		{ command: "freeclaim [Bots] <IDs>", access: "Master", description: "Claims listed offers first for the given bot instances, whatever the rules say. IDs are AppIDs or sub/ID, separated by commas." },
		{ command: "freeadd [Bots] <IDs>", access: "Master", description: "Adds free games by AppID, sub/ID or store link and queues them for the given bot instances." },
		{ command: "freeskip [Bots] <IDs>", access: "Master", description: "Leaves listed offers out for the given bot instances." },
		{ command: "freehistory [Bots] [Count]", access: "Master", description: "Shows what the given bot instances claimed, latest first." },
		{ command: "freecollections [Bots]", access: "Master", description: "Lists the library's collections, and how many games each has." },
		{ command: "freecollect [Bots] <AppIDs>", access: "Master", description: "Adds games you already have to the collections named in Rules." },
		{ command: "freerepair [Bots]", access: "Master", description: "Repairs collections saved by version 7.1.0.1, which the Steam app can't read." },
		{ command: "freecheck", access: "Master", description: "Looks for new offers now." },
	];
	const NAMES = COMMANDS.map((entry) => entry.command.split(" ")[0]);
	const paramsOf = (name) => {
		const entry = COMMANDS.find((candidate) => candidate.command.split(" ")[0] === name);
		return entry ? entry.command.split(" ").slice(1) : [];
	};

	const nameOf = (text) => text.trim().split(/\s+/)[0].toLowerCase();

	const span = (className, text) => {
		const element = document.createElement("span");
		element.className = className;
		element.textContent = text;
		return element;
	};

	// ---------- matches ----------
	// The commands that take offers from the list, and the states those may be in for the bot. freeadd is for what isn't listed.
	const CLAIMABLE = ["queued", "skipped", "failed"];
	const OFFERED = {
		freeclaim: { states: CLAIMABLE, id: (offer) => offer.Key },
		freeskip: { states: CLAIMABLE.filter((state) => state !== "skipped"), id: (offer) => offer.Key },
		freecollect: { states: ["claimed", "owned"], id: (offer) => String(offer.AppID) },
	};

	// This bot's offers for a command. Giveaways come first: always-free games would bury them.
	function offersFor(name, offers, bot) {
		const { states, id } = OFFERED[name];
		const items = new Map();
		for (const paid of [true, false]) {
			for (const { Offer: offer, Bots: bots } of offers) {
				const own = bots.find((entry) => entry.Bot === bot);
				if (!own || !states.includes(own.State) || Boolean(offer.Price) !== paid || !offer.AppID && name === "freecollect") continue;
				if (!items.has(id(offer))) items.set(id(offer), { value: id(offer), label: name === "freecollect" ? offer.Name : `${offer.Name}, ${own.State}` });
			}
		}
		return [...items.values()];
	}

	// What is being typed, as { name, what, start, piece, taken, bots }: what to look for, where it starts in the text, and what
	// the command says already. Null when there is nothing to offer.
	function reading(text, botNames) {
		const words = text.trimStart().split(" ");
		const name = words[0].toLowerCase();
		if (words.length === 1) return name.length > 2 && !NAMES.includes(name) ? { name, what: ["command"], start: text.length - words[0].length, piece: name, taken: [], bots: null } : null;
		if (!NAMES.includes(name)) return null;

		const known = [...botNames.map((bot) => bot.toLowerCase()), "asf"];
		const isBots = (word) => word.split(",").every((part) => part.startsWith("@") || known.includes(part.toLowerCase()));
		const named = words.length > 2 && isBots(words[1]);
		const [first, ...params] = paramsOf(name);
		const last = words[words.length - 1];
		const place = words.length - (named ? 3 : 2);
		const what = [];
		if (words.length === 2 && first) what.push("bot");
		const param = params[place];
		if (OFFERED[name] && param) what.push("offer");
		if (!what.length) return null;

		// A comma starts the next one where a list fits
		const list = (param && /s>$/.test(param)) || words.length === 2;
		const cut = list ? last.lastIndexOf(",") + 1 : 0;
		return {
			name, what, start: text.length - last.length + cut, piece: last.slice(cut).toLowerCase(), taken: last.slice(0, cut).toLowerCase().split(",").filter(Boolean),
			bots: named ? words[1] : null
		};
	}

	// Exact starts first, then matches inside; a value already typed out in full isn't offered again
	function matching(items, { piece, taken }) {
		const rest = items.filter((item) => !taken.includes(item.value.toLowerCase()));
		if (!piece) return rest;
		const starts = (item) => item.value.toLowerCase().startsWith(piece) || item.label.toLowerCase().startsWith(piece);
		const has = (item) => item.value.toLowerCase().includes(piece) || item.label.toLowerCase().includes(piece);
		if (rest.some((item) => item.value.toLowerCase() === piece)) return [];
		return [...rest.filter(starts), ...rest.filter((item) => !starts(item) && has(item))];
	}

	const stored = (key) => { try { return localStorage.getItem(key); } catch { return null; } };
	function password() {
		const own = stored("freebies-ipc-password");
		if (own) return own;
		const saved = stored("asf-ui:ipc-password");
		try { return JSON.parse(saved); } catch { return saved; }
	}

	async function get(base, path) {
		const headers = { Accept: "application/json" };
		const key = password();
		if (typeof key === "string" && key) headers.Authentication = key;
		const response = await fetch(`${base}Api/${path}`, { cache: "no-store", headers });
		let json = null;
		try { json = await response.json(); } catch { /* not JSON */ }
		if (!response.ok || !json || json.Success === false) throw new Error((json && json.Message) || `HTTP ${response.status}`);
		return json.Result;
	}

	const SHOWN = 6;
	const TITLES = { command: "Commands", bot: "Bots", offer: "Offers" };

	function attach(vm, base) {
		const terminal = vm.$el.querySelector(".terminal");
		const input = vm.$el.querySelector(".terminal__input:not(.terminal__input--autocomplete)");
		if (!terminal || !input) return;
		addStyle();

		const list = document.createElement("div");
		list.className = "freebies-matches";
		list.id = "freebies-matches";
		list.hidden = true;
		terminal.append(list);

		// Kept for a while; what is known already shows until the new answer is there
		const answers = new Map();
		function once(key, ask) {
			const known = answers.get(key);
			if (known && Date.now() - known.at < 15000) return known;
			const answer = { at: Date.now(), value: known && known.value };
			answers.set(key, answer);
			Promise.resolve().then(ask).then((value) => { answer.value = value; }, (error) => { answer.error = error; answer.at = Date.now(); }).then(safely(show));
			return answer;
		}

		const bots = () => { try { return vm.$store.getters["bots/bots"] || []; } catch { return []; } };

		// The bot a command goes to: the first one named, else the one ASF gives the page's commands to
		function botFor(named) {
			const names = bots().map((bot) => bot.name);
			const first = named && names.find((name) => name.toLowerCase() === named.split(",")[0].toLowerCase());
			if (first) return { value: first };
			const settings = once("asf", () => get(base, "ASF"));
			if (!settings.value && !settings.error) return settings;
			const usual = settings.value && settings.value.GlobalConfig && settings.value.GlobalConfig.DefaultBot;
			return { value: names.find((name) => name === usual) || [...names].sort()[0] };
		}

		function find(what, state) {
			if (what === "command") return { value: COMMANDS.filter((entry) => entry.command.startsWith(state.piece)).map((entry) => ({ value: entry.command.split(" ")[0], label: entry.command.split(" ").slice(1).join(" ") })) };
			if (what === "bot") return { value: [...bots().map((bot) => ({ value: bot.name, label: bot.status === "offline" || bot.status === "disabled" ? "bot, offline" : "bot" })), { value: "ASF", label: "every bot" }] };

			const bot = botFor(state.bots);
			if (!bot.value) return bot;
			const overview = once("offers", () => get(base, "Freebies"));
			return overview.value ? { value: offersFor(state.name, overview.value.Offers, bot.value) } : overview;
		}

		let shown = [];
		let start = 0;
		let closedFor = null;

		function hide() {
			shown = [];
			list.hidden = true;
			list.replaceChildren();
			input.removeAttribute("aria-activedescendant");
			input.removeAttribute("aria-controls");
		}

		function pick(value) {
			vm.command = vm.command.slice(0, start) + value;
			input.focus();
			vm.$nextTick(() => input.setSelectionRange(input.value.length, input.value.length));
		}

		function show() {
			if (!terminal.isConnected) return;
			const text = vm.command;
			const state = text === closedFor ? null : reading(text, bots().map((bot) => bot.name));
			if (!state) return hide();
			const found = state.what.map((what) => find(what, state));
			const items = matching(found.flatMap((answer) => answer.value || []), state);
			const waiting = found.some((answer) => !answer.value && !answer.error);
			const failed = found.find((answer) => answer.error);
			if (!items.length && !waiting && !failed) return hide();

			shown = items.slice(0, SHOWN);
			start = state.start;
			const title = document.createElement("div");
			title.className = "freebies-matches__title";
			title.setAttribute("role", "status");
			title.textContent = [
				state.what.map((what) => TITLES[what]).join(" and "),
				items.length > shown.length ? `, ${shown.length} of ${items.length}` : "",
				waiting ? ", loading…" : failed ? `: ${failed.error.message}` : ""
			].join("");
			const options = document.createElement("div");
			options.setAttribute("role", "listbox");
			options.setAttribute("aria-label", "Matches");
			options.append(...shown.map((item, index) => {
				const option = document.createElement("div");
				option.className = "freebies-matches__item";
				option.id = `freebies-match-${index}`;
				option.setAttribute("role", "option");
				option.setAttribute("aria-selected", String(index === 0));
				option.append(span("freebies-matches__value", item.value), span("freebies-matches__label", item.label), span("freebies-matches__key", index ? "" : "Tab"));
				// Not on mousedown: that would take the focus from the input
				option.addEventListener("mousedown", (event) => event.preventDefault());
				option.addEventListener("click", (event) => { event.stopPropagation(); pick(item.value); });
				return option;
			}));
			list.replaceChildren(title, options);
			list.hidden = false;
			input.setAttribute("aria-controls", list.id);
			if (shown.length) input.setAttribute("aria-activedescendant", "freebies-match-0"); else input.removeAttribute("aria-activedescendant");
			list.scrollIntoView({ block: "nearest" });
		}

		const safely = (work) => (...args) => { try { work(...args); } catch { hide(); } };
		vm.$watch("command", safely(() => { closedFor = null; show(); }));

		// Before ASF-ui's own Tab, which only completes what starts with the typed text
		terminal.addEventListener("keydown", safely((event) => {
			if (event.target !== input || event.isComposing) return;
			if (event.key === "Tab" && !event.shiftKey && !event.ctrlKey && !event.altKey && shown.length) {
				event.preventDefault();
				event.stopPropagation();
				pick(shown[0].value);
			} else if (event.key === "Escape" && !list.hidden) {
				closedFor = vm.command;
				hide();
			} else if (event.key === "Enter" && NAMES.includes(nameOf(vm.command))) {
				// The command may change what is offered next
				answers.delete("offers");
			}
		}), true);
	}

	function addStyle() {
		if (document.getElementById("freebies-commands-style")) return;
		const style = document.createElement("style");
		style.id = "freebies-commands-style";
		// ASF-ui's terminal is black in both themes, so these colours are too
		style.textContent = `
			.freebies-matches { border: 1px solid #4a555c; background: #14191c; color: #fff; line-height: 1.3; margin: .5em 0 .5em 1.2em; max-width: 48em; }
			.freebies-matches__title { color: #a3a9ad; padding: .4em .8em; }
			.freebies-matches__item { align-items: center; cursor: pointer; display: grid; gap: 1em; grid-template-columns: minmax(0, 24ch) minmax(0, 1fr) 3ch; overflow-wrap: anywhere; padding: .4em .8em; }
			.freebies-matches__item[aria-selected="true"], .freebies-matches__item:hover { background: #1f4d66; }
			.freebies-matches__label, .freebies-matches__key { color: #c3c9cd; }
			@media (max-width: 700px) {
				.freebies-matches { margin-left: 0; }
				.freebies-matches__item { grid-template-columns: minmax(0, 1fr) minmax(0, 1fr); min-height: 44px; box-sizing: border-box; }
				.freebies-matches__key { display: none; }
			}
		`;
		document.head.append(style);
	}

	const api = { COMMANDS, attach, matching, offersFor, reading };
	if (typeof module === "object" && module.exports) module.exports = api; else window.FreebiesCommands = api;
})();
