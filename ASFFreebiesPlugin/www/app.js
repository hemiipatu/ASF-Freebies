"use strict";

// Freebies for ASF: talks to the plugin's /Api/Freebies endpoints on the same ASF IPC server.
(() => {
	const $ = (id) => document.getElementById(id);
	const API = "../Api/Freebies";
	// Must match the plugin DLL's version (checked by the build); a mismatch means www and the DLL were copied from different builds
	const PAGE_VERSION = "7.1.0.6";
	const STORE_PASSWORD = "freebies-ipc-password";
	const STORE_BOT = "freebies-bot"; // "" for all bots
	const STORE_SHOW = "freebies-show";
	// ASF-ui keeps its settings in the same origin's localStorage, JSON encoded, under "asf-ui:<key>"
	const ASF_UI_PASSWORD = "asf-ui:ipc-password";
	const POLL_MS = 5000;
	const REDRAW_MS = 60000; // times left on screen

	const params = new URLSearchParams(location.search);
	const EMBEDDED = params.get("embedded") === "1" && window.parent !== window;

	const KINDS = { game: "Game", dlc: "DLC", free: "Always free", demo: "Demo", playtest: "Playtest", unknown: "Package" };
	const PILLS = {
		claimed: ["running", "Claimed"], owned: ["running", "In library"], queued: ["queued", "Queued"],
		failed: ["error", "Failed"], skipped: ["", "Skipped"], ended: ["", "Ended"]
	};

	const state = {
		data: null, // the last overview
		bot: load(STORE_BOT) || "",
		tab: "now",
		show: ["wanted", "skipped", "all"].includes(load(STORE_SHOW)) ? load(STORE_SHOW) : "wanted",
		signature: "",
		drawnAt: 0,
		rules: null
	};

	// ---------- storage (may be unavailable) ----------
	function load(key) {
		try { return localStorage.getItem(key); } catch { return null; }
	}

	function save(key, value) {
		try {
			if (value === null) localStorage.removeItem(key); else localStorage.setItem(key, value);
		} catch { /* ignore */ }
	}

	// ---------- API ----------
	let asking = null; // one password question at a time, whoever needs it

	async function api(path = "", options = {}, retried = false) {
		const headers = { "Accept": "application/json" };
		// Our own saved password first, else the one ASF-ui saved; we only ask when both are missing or rejected
		const password = load(STORE_PASSWORD) || asfUiPassword();
		if (password) headers["Authentication"] = password;
		if (options.body !== undefined) headers["Content-Type"] = "application/json";

		const response = await fetch(`${API}${path}`, {
			method: options.method || "GET",
			cache: "no-store",
			headers,
			body: options.body !== undefined ? JSON.stringify(options.body) : undefined
		});

		if ((response.status === 401 || response.status === 403) && !retried) {
			if (response.status === 403) save(STORE_PASSWORD, null);
			asking = asking || askPassword(response.status === 403).finally(() => { asking = null; });
			if (await asking) return api(path, options, true);
			throw new Error("IPC password required.");
		}

		let json = null;
		try { json = await response.json(); } catch { /* not JSON */ }

		if (!response.ok || !json || json.Success === false) {
			throw new Error((json && json.Message) || `Request failed (HTTP ${response.status}).`);
		}

		return json;
	}

	const post = (path, body) => api(path, { method: "POST", body: body || {} });

	function askPassword(wrong) {
		return new Promise((resolve) => {
			const dialog = $("password-dialog");
			dialog.querySelector("p").textContent = wrong
				? "That password was rejected. Too many wrong attempts make ASF block this IP for a while."
				: "ASF asks for its IPC password. It's stored in this browser only.";
			$("password").value = "";
			dialog.returnValue = "";
			dialog.addEventListener("close", () => {
				const ok = dialog.returnValue === "ok" && $("password").value.length > 0;
				if (ok) save(STORE_PASSWORD, $("password").value);
				resolve(ok);
			}, { once: true });
			dialog.showModal();
		});
	}

	function asfUiPassword() {
		const raw = load(ASF_UI_PASSWORD);
		if (!raw) return null;
		try {
			const value = JSON.parse(raw);
			return typeof value === "string" && value ? value : null;
		} catch {
			return raw;
		}
	}

	// ---------- look like ASF-ui ----------
	// theme.js (loaded in <head>) has already applied ASF-ui's theme and keeps following it
	if (EMBEDDED) document.body.classList.add("embedded");

	// ---------- icons (ASF-ui's Font Awesome set, see icons.js) ----------
	function icon(name) {
		const span = document.createElement("span");
		span.className = "icon";
		const data = window.FB_ICONS && window.FB_ICONS[name];
		if (data) {
			const svg = document.createElementNS("http://www.w3.org/2000/svg", "svg");
			svg.setAttribute("viewBox", `0 0 ${data[0]} ${data[1]}`);
			svg.setAttribute("aria-hidden", "true");
			const path = document.createElementNS("http://www.w3.org/2000/svg", "path");
			path.setAttribute("d", data[2]);
			svg.appendChild(path);
			span.appendChild(svg);
		}
		return span;
	}

	// ASF-ui style tooltips for everything with a title (including cards and buttons created later)
	if (window.FbTooltip) window.FbTooltip.enable("[title], [data-tooltip]");

	for (const placeholder of document.querySelectorAll(".icon[data-icon]")) {
		placeholder.replaceWith(icon(placeholder.dataset.icon));
	}

	// ---------- UI helpers ----------
	let toastTimer = 0;

	function toast(message, isError = false) {
		const node = $("toast");
		node.textContent = message;
		node.classList.toggle("error", isError);
		node.hidden = false;
		clearTimeout(toastTimer);
		toastTimer = setTimeout(() => { node.hidden = true; }, isError ? 8000 : 4000);
	}

	function el(tag, props = {}, ...children) {
		const node = document.createElement(tag);
		for (const [key, value] of Object.entries(props)) {
			if (key === "class") node.className = value;
			else if (key.startsWith("on")) node.addEventListener(key.slice(2), value);
			else if (value !== undefined && value !== null && value !== false) node.setAttribute(key, value === true ? "" : value);
		}
		for (const child of children) {
			if (child !== null && child !== undefined && child !== "") node.append(child);
		}
		return node;
	}

	const plural = (count, one) => `${count} ${one}${count === 1 ? "" : "s"}`;
	const now = () => Math.floor(Date.now() / 1000);

	function duration(seconds) {
		const minutes = Math.max(1, Math.floor(seconds / 60));
		if (minutes < 60) return `${minutes}m`;
		const hours = Math.floor(minutes / 60);
		if (hours < 24) return minutes % 60 && hours < 10 ? `${hours}h ${minutes % 60}m` : `${hours}h`;
		const days = Math.floor(hours / 24);
		return hours % 24 && days < 7 ? `${days}d ${hours % 24}h` : `${days}d`;
	}

	const day = (unix) => new Date(unix * 1000).toLocaleDateString("en-GB", { day: "numeric", month: "long", year: "numeric" });
	const time = (unix) => new Date(unix * 1000).toLocaleTimeString("en-GB", { hour: "2-digit", minute: "2-digit" });
	const dayAndTime = (unix) => (day(unix) === day(now()) ? time(unix) : `${day(unix)}, ${time(unix)}`);

	// GamerPower writes "2027-01-04 23:59:00"
	function keyEnds(text) {
		const date = new Date(`${text.slice(0, 10)}T12:00:00`);
		return Number.isNaN(date.getTime()) ? text : day(date.getTime() / 1000);
	}

	// Pictures sit on a tile with the game's initial, which stays when Steam has none. Kept between redraws, so they don't flash.
	const artTiles = new Map();

	function art(item, name, size, slot) {
		const id = `${slot}|${size}|${item}`;
		if (artTiles.has(id)) return artTiles.get(id);
		const letter = ((name || "").match(/[\p{L}\p{N}]/u) || ["?"])[0].toUpperCase();
		const img = el("img", { alt: "", loading: "lazy" });
		const tile = el("span", { class: `fb-art fb-art--${size}`, "aria-hidden": "true" }, el("i", { class: "fb-art__letter" }, letter), img);
		if (/^https:\/\//.test(item)) {
			img.addEventListener("load", () => { tile.dataset.art = "loaded"; });
			// Try once more after a hiccup; after that the letter stays
			img.addEventListener("error", () => { setTimeout(() => { img.src = item; }, 3000); }, { once: true });
			img.src = item;
		}
		artTiles.set(id, tile);
		return tile;
	}

	const storeLink = (offer) => (offer.AppID ? `https://store.steampowered.com/app/${offer.AppID}/` : null);

	function nameLink(name, href) {
		return href ? el("a", { class: "fb-name", href, target: "_blank", rel: "noopener noreferrer", title: "Open the store page" }, name) : el("span", { class: "fb-name" }, name);
	}

	const priceParts = (offer) => (offer.Price ? [" · ", el("span", { class: "fb-old" }, el("span", { class: "sr" }, "normally "), offer.Price), " Free"] : []);

	// Redraw a list without losing keyboard focus: buttons carry data-focus
	function redraw(box, children) {
		const active = document.activeElement && box.contains(document.activeElement) ? document.activeElement.dataset.focus : null;
		box.replaceChildren(...children);
		if (active) {
			const same = [...box.querySelectorAll("[data-focus]")].find((node) => node.dataset.focus === active);
			if (same) same.focus({ preventScroll: true });
		}
	}

	// ---------- what the chosen bot (or all of them) does with an offer ----------
	const botsShown = () => (state.data ? state.data.Bots.filter((bot) => !state.bot || bot.Name === state.bot) : []);
	const STATE_ORDER = ["queued", "claimed", "failed", "owned", "skipped", "ended"];

	function outcome(view) {
		const mine = view.Bots.filter((entry) => !state.bot || entry.Bot === state.bot);
		if (!mine.length) return { state: "", reason: "", bots: [] };
		const first = STATE_ORDER.find((name) => mine.some((entry) => entry.State === name));
		const same = mine.filter((entry) => entry.State === first);
		const reasons = [...new Set(same.map((entry) => entry.Reason).filter(Boolean))];
		return { state: first, reason: reasons.length === 1 ? reasons[0] : reasons.length ? "Different reasons for each bot" : "", bots: mine, retryAt: same[0].RetryAt };
	}

	const limited = (offer) => offer.Kind === "game" || offer.Kind === "dlc";
	const wanted = (view, result) => !result.state || ["queued", "claimed", "failed"].includes(result.state) || (result.state === "owned" && limited(view.Offer));

	const perBot = (result) => (result.bots.length > 1 ? result.bots.map((entry) => `${entry.Bot}: ${(PILLS[entry.State] || ["", entry.State])[1].toLowerCase()}${entry.State !== "owned" && entry.Reason ? ` (${entry.Reason})` : ""}`).join("\n") : null);

	// ---------- drawing ----------
	function drawHeader() {
		const data = state.data;
		const names = data.Bots.map((bot) => bot.Name);
		if (state.bot && !names.includes(state.bot)) state.bot = "";

		const select = $("bot");
		const options = JSON.stringify(names);
		if (select.dataset.names !== options) {
			select.dataset.names = options;
			select.replaceChildren(el("option", { value: "" }, "All bots"), ...names.map((name) => el("option", { value: name }, name)));
		}
		select.value = state.bot;
		select.disabled = names.length === 0;

		const bots = botsShown();
		const used = bots.reduce((sum, bot) => sum + bot.Used, 0);
		const limit = bots.reduce((sum, bot) => sum + bot.Limit, 0);
		const percent = limit ? Math.min(100, Math.round((used / limit) * 100)) : 0;
		$("overall").hidden = !bots.length;
		$("ring").style.strokeDasharray = `${percent} 100`;
		$("used-percent").textContent = `${percent}%`;
		$("used").textContent = used;
		$("limit").textContent = limit;
		const total = data.Totals.find((entry) => entry.Bot === state.bot) || { Count: 0, Worth: "" };
		$("kept").textContent = total.Count;
		$("worth").textContent = total.Worth ? `worth ${total.Worth}` : "";

		$("n-queue").textContent = bots.reduce((sum, bot) => sum + bot.Queue.length, 0) || "";
		$("checked").textContent = data.Checking ? "Checking now…"
			: data.LastCheck ? `Checked ${duration(now() - data.LastCheck)} ago · next check ${data.NextCheck > now() ? `in ${duration(data.NextCheck - now())}` : "soon"}` : "The first check starts soon";
		$("check").disabled = data.Checking;

		const problems = [...data.Errors.map((error) => `${error}; the next check tries again.`)];
		if (!names.length) problems.push("ASF has no bots yet. Add one to claim these.");
		if (!data.DataFolder) problems.push("The plugin can't write to its folder, so rules and history are lost when ASF stops.");
		$("problem").textContent = problems.join(" ");
		$("problem").hidden = !problems.length;

		const line = $("version");
		const mismatch = data.Version !== PAGE_VERSION;
		line.classList.toggle("warning", mismatch);
		line.textContent = mismatch
			? `Page ${PAGE_VERSION} doesn't match plugin DLL ${data.Version}: copy the DLL and the www folder from the same build, then restart ASF.`
			: `Freebies for ASF ${data.Version}${data.DataFolder ? ` · data in ${data.DataFolder}` : ""}`;
	}

	function drawOffers() {
		const views = state.data.Offers.map((view) => ({ view, result: outcome(view) }));
		const groups = { wanted: views.filter(({ view, result }) => wanted(view, result)), skipped: views.filter(({ view, result }) => !wanted(view, result)), all: views };

		for (const chip of document.querySelectorAll("[data-show]")) {
			const active = chip.dataset.show === state.show;
			chip.classList.toggle("active", active);
			chip.setAttribute("aria-pressed", String(active));
			chip.querySelector(".fb-count").textContent = groups[chip.dataset.show].length;
		}

		const list = groups[state.show];
		$("offers-empty").hidden = list.length > 0;
		$("offers-empty").textContent = !state.data.LastCheck ? "Looking for offers…"
			: state.show === "wanted" ? `Nothing to claim right now.${groups.skipped.length ? ` ${plural(groups.skipped.length, "offer")} skipped by your rules.` : ""}`
				: state.show === "skipped" ? "Nothing is skipped." : "Nothing found right now.";

		redraw($("offers"), list.map(({ view, result }) => {
			const offer = view.Offer;
			const [pillClass, pillText] = PILLS[result.state] || ["", "Found"];
			const reason = ["skipped", "failed"].includes(result.state) ? result.reason : result.retryAt > now() ? `${result.reason ? `${result.reason}. ` : ""}Trying again at ${time(result.retryAt)}` : "";
			// Something is left to claim when at least one of the bots shown hasn't got it and isn't about to
			const open = result.bots.some((entry) => ["skipped", "failed"].includes(entry.State));
			const queued = result.state === "queued";
			const action = open || queued ? el("button", {
				type: "button", class: "fb-ghost fb-ghost--confirm", "data-focus": `claim ${offer.Key}`,
				"aria-label": `${open && !queued ? "Claim anyway" : "Claim now"}: ${offer.Name}`,
				title: open && !queued ? "Claim it, whatever the rules say" : "Move it to the front of the queue",
				onclick: (event) => act(event.currentTarget, "/Claim", offer.Key, `${offer.Name} goes first`)
			}, open && !queued ? "Claim anyway" : "Claim now") : null;
			const left = offer.Ends > now() ? el("span", { class: "fb-progress", title: `Ends ${dayAndTime(offer.Ends)}` }, `${duration(offer.Ends - now())} left`) : null;
			return el("article", { class: "card" },
				art(offer.Art || offer.Key, offer.Name, "card", "now"), left,
				el("div", { class: "fb-text" }, nameLink(offer.Name, storeLink(offer)),
					el("small", {}, KINDS[offer.Kind] || offer.Kind, ...priceParts(offer)),
					reason ? el("small", {}, reason) : null),
				el("div", { class: "fb-foot" }, el("span", { class: `state-pill ${pillClass}`, title: perBot(result) }, pillText), action));
		}));

		const keys = state.data.Keys;
		$("keys").hidden = keys.length === 0;
		redraw($("keys-list"), keys.map((key) => el("li", { class: "row" },
			art(key.Art || key.Url, key.Title, "row", "keys"),
			el("div", { class: "text" }, el("div", { class: "name" }, key.Title), el("div", { class: "meta" }, [key.Worth && `Worth ${key.Worth}`, key.Ends && `ends ${keyEnds(key.Ends)}`].filter(Boolean).join(" · ") || "No end date")),
			el("a", { class: "fb-ghost fb-ghost--confirm", href: key.Url, target: "_blank", rel: "noopener noreferrer", "data-focus": `key ${key.Url}`, "aria-label": `Open ${key.Title}` }, "Open"))));
	}

	function row(slot, picture, name, href, meta, ...rest) {
		return el("li", { class: "row" }, art(picture, name, "row", slot),
			el("div", { class: "text" }, el("div", { class: "name" }, nameLink(name, href)), el("div", { class: "meta" }, ...meta)), ...rest);
	}

	const heading = (text, note) => el("div", { class: "fb-group" }, el("h3", {}, text), note ? el("small", {}, note) : null);

	function drawQueue() {
		const offers = new Map(state.data.Offers.map((view) => [view.Offer.Key, view]));
		redraw($("queue"), botsShown().flatMap((bot) => {
			const note = bot.Pause ? `${bot.Pause}${bot.PauseUntil ? ` until ${time(bot.PauseUntil)}` : ""}`
				: !bot.AccountKnown ? "Waiting: reading the library" : bot.Queue.length ? "Claiming" : "";
			const rows = bot.Queue.filter((key) => offers.has(key)).map((key, index) => {
				const view = offers.get(key);
				const offer = view.Offer;
				const own = view.Bots.find((entry) => entry.Bot === bot.Name) || {};
				const retry = own.RetryAt > now();
				const ready = !bot.Pause && bot.AccountKnown;
				return row(`queue ${bot.Name}`, offer.Art || offer.Key, offer.Name, storeLink(offer),
					[KINDS[offer.Kind] || offer.Kind, offer.Ends ? ` · ends in ${duration(offer.Ends - now())}` : "", own.Reason ? ` · ${own.Reason}` : ""],
					el("button", {
						type: "button", class: "fb-ghost fb-queue-button", "data-focus": `skip ${bot.Name} ${key}`, title: "Skip it", "aria-label": `Skip ${offer.Name} for ${bot.Name}`,
						onclick: (event) => act(event.currentTarget, "/Skip", key, `${offer.Name} skipped for ${bot.Name}`, bot.Name)
					}, icon("xmark")),
					el("span", { class: `state-pill ${retry ? "" : index === 0 && ready ? "running" : "queued"}` }, retry ? `Again at ${time(own.RetryAt)}` : index === 0 && ready ? "Next" : `Number ${index + 1}`));
			});
			return [heading(bot.Name, note), el("ul", { class: "list" }, ...(rows.length ? rows : [el("li", { class: "muted" }, "Nothing waiting.")]))];
		}));
		if (!state.data.Bots.length) $("queue").replaceChildren(el("p", { class: "muted" }, "Nothing waiting."));
	}

	let historyFor = null;

	async function drawHistory() {
		const bot = state.bot;
		const wasFor = historyFor;
		historyFor = bot;
		let entries;
		try {
			entries = (await api(`/History${bot ? `?bot=${encodeURIComponent(bot)}` : ""}`)).Result;
		} catch (error) {
			if (wasFor !== bot) $("history").replaceChildren(el("p", { class: "error-text" }, error.message));
			return;
		}
		if (bot !== state.bot || state.tab !== "history") return;
		if (!entries.length) {
			$("history").replaceChildren(el("p", { class: "muted" }, "Nothing claimed yet."));
			return;
		}
		const days = new Map();
		for (const entry of entries) {
			const key = day(entry.At);
			if (!days.has(key)) days.set(key, []);
			days.get(key).push(entry);
		}
		const today = day(now());
		redraw($("history"), [...days].flatMap(([label, items]) => [heading(label === today ? "Today" : label), el("ul", { class: "list" }, ...items.map((entry) =>
			row(`history ${entry.At} ${entry.Bot}`, entry.Art || entry.Key, entry.Name, storeLink(entry),
				[[KINDS[entry.Kind] || entry.Kind, entry.Price, entry.Bot, time(entry.At)].filter(Boolean).join(" · "), entry.Detail ? el("div", {}, entry.Detail) : ""],
				el("span", { class: `state-pill ${entry.Success ? "running" : "error"}` }, entry.Success ? "Claimed" : "Failed"))))]));
	}

	// ---------- rules ----------
	let saving = Promise.resolve(); // one save at a time, in order

	async function drawRules() {
		const bot = state.bot;
		try {
			const result = (await api(`/Rules${bot ? `?bot=${encodeURIComponent(bot)}` : ""}`)).Result;
			if (bot === state.bot) showRules(result);
		} catch (error) {
			toast(error.message, true);
		}
	}

	function showRules(result) {
		state.rules = result;
		$("rules-scope").textContent = state.bot ? "" : "For all bots. Pick a bot above to give it rules of its own.";
		$("rules-scope").hidden = Boolean(state.bot);
		$("own-box").hidden = !state.bot;
		$("own-label").textContent = `Own rules for ${state.bot}`;
		$("own").checked = result.Own;
		for (const box of document.querySelectorAll("[data-rules]")) box.disabled = Boolean(state.bot) && !result.Own;
		for (const input of document.querySelectorAll("[data-rule], [data-source]")) {
			const value = input.dataset.rule ? result.Rules[input.dataset.rule] : result.Sources[input.dataset.source];
			if (input.type === "checkbox") input.checked = value; else input.value = value;
		}
		$("notify-note").textContent = state.data && !state.data.CanNotify
			? "Set SteamOwnerID in ASF's config first; messages go there" : "Sent over Steam chat to SteamOwnerID in ASF's config";
	}

	function saveRules(body) {
		const bot = state.bot;
		saving = saving.then(async () => {
			try {
				const result = (await post("/Rules", { Bot: bot || null, ...body })).Result;
				if (bot === state.bot) state.rules = result;
				toast("Saved");
			} catch (error) {
				toast(error.message, true);
				if (bot === state.bot) drawRules();
			}
			refresh();
		});
		return saving;
	}

	function changed(input) {
		if (!state.rules) return;
		const source = Boolean(input.dataset.source);
		const name = source ? input.dataset.source : input.dataset.rule;
		const values = source ? state.rules.Sources : state.rules.Rules;
		if (input.type !== "checkbox" && (!input.checkValidity() || (input.value === "" && !("optional" in input.dataset)))) {
			toast(input.type === "number" ? `Enter a whole number from ${input.min} to ${input.max}.` : source ? "Enter two letters, such as GB." : "Enter a name for the collection.", true);
			input.value = values[name];
			return;
		}
		values[name] = input.type === "checkbox" ? input.checked : input.type === "number" ? Number(input.value) : source ? input.value.toUpperCase() : input.value.trim();
		if (input.type !== "checkbox") input.value = values[name];
		// Rules go to the bot shown (or to all); sources are always for all bots, so the bot's own rules go along unchanged
		saveRules(source ? { Rules: state.bot && !state.rules.Own ? null : state.rules.Rules, Sources: values } : { Rules: values });
	}

	for (const input of document.querySelectorAll("[data-rule], [data-source]")) {
		input.addEventListener("change", () => changed(input));
	}

	$("own").addEventListener("change", async () => {
		await saveRules({ Rules: $("own").checked ? state.rules.Rules : null });
		drawRules();
	});

	// ---------- actions ----------
	async function act(button, path, key, done, bot = state.bot) {
		button.disabled = true;
		try {
			await post(path, { Bot: bot || null, Key: key });
			toast(done);
		} catch (error) {
			toast(error.message, true);
		}
		button.disabled = false;
		await refresh(true);
	}

	$("check").addEventListener("click", async () => {
		$("check").disabled = true;
		$("checked").textContent = "Checking now…";
		try {
			toast((await post("/Check")).Message);
		} catch (error) {
			toast(error.message, true);
		}
		$("check").disabled = false;
		refresh(true);
	});

	$("add-form").addEventListener("submit", async (event) => {
		event.preventDefault();
		const input = $("add");
		const button = event.submitter || event.target.querySelector("button");
		if (!input.value.trim()) {
			input.focus();
			return;
		}
		button.disabled = true;
		try {
			toast((await post("/Add", { Bot: state.bot || null, Key: input.value.trim() })).Message);
			input.value = "";
		} catch (error) {
			toast(error.message, true);
		}
		button.disabled = false;
		refresh(true);
	});

	$("bot").addEventListener("change", () => {
		state.bot = $("bot").value;
		save(STORE_BOT, state.bot || null);
		draw();
	});

	for (const chip of document.querySelectorAll("[data-show]")) {
		chip.addEventListener("click", () => {
			state.show = chip.dataset.show;
			save(STORE_SHOW, state.show);
			drawOffers();
		});
	}

	// ---------- tabs ----------
	const tabs = [...document.querySelectorAll("[data-tab]")];

	function openTab(name, focus = false) {
		state.tab = name;
		for (const tab of tabs) {
			const active = tab.dataset.tab === name;
			tab.classList.toggle("active", active);
			tab.setAttribute("aria-selected", String(active));
			tab.tabIndex = active ? 0 : -1;
			$(`tab-${tab.dataset.tab}`).hidden = !active;
			if (active && focus) tab.focus();
		}
		draw();
	}

	tabs.forEach((tab, index) => {
		tab.addEventListener("click", () => openTab(tab.dataset.tab));
		tab.addEventListener("keydown", (event) => {
			const step = { ArrowLeft: index - 1, ArrowRight: index + 1, Home: 0, End: tabs.length - 1 }[event.key];
			if (step === undefined) return;
			event.preventDefault();
			openTab(tabs[(step + tabs.length) % tabs.length].dataset.tab, true);
		});
	});

	// ---------- keeping up ----------
	function draw() {
		if (!state.data) return;
		state.drawnAt = Date.now();
		drawHeader();
		if (state.tab === "now") drawOffers();
		else if (state.tab === "queue") drawQueue();
		else if (state.tab === "history") drawHistory();
		else drawRules();
	}

	let refreshing = null;

	async function refresh(again = false) {
		if (refreshing) {
			await refreshing;
			if (!again) return;
		}
		refreshing = (async () => {
			try {
				const data = (await api()).Result;
				const signature = JSON.stringify({ ...data, Now: 0 });
				state.data = data;
				if (signature === state.signature && Date.now() - state.drawnAt < REDRAW_MS) return;
				state.signature = signature;
				// The rules tab isn't redrawn under the user's hands; only its header follows
				if (state.tab === "rules" && state.rules) drawHeader(); else draw();
			} catch (error) {
				$("problem").textContent = state.data ? `ASF doesn't answer: ${error.message}` : error.message;
				$("problem").hidden = false;
				state.signature = "";
			}
		})();
		await refreshing;
		refreshing = null;
	}

	let embedHidden = false;
	const unseen = () => document.hidden || embedHidden || $("password-dialog").open;

	setInterval(() => { if (!unseen()) refresh(); }, POLL_MS);
	document.addEventListener("visibilitychange", () => { if (!unseen()) refresh(); });

	(async () => {
		// Opened on its own: show it inside ASF-ui instead, so it always looks native (add ?standalone=1 to opt out)
		await refresh();
		if (!EMBEDDED && state.data && state.data.AsfUiIntegrated && params.get("standalone") !== "1" && window.top === window) {
			location.replace("/#freebies");
		}
	})();

	// ---------- inside ASF-ui ----------
	// asf-ui-menu.js keeps this page loaded while you're elsewhere in ASF-ui (leaving Freebies only hides it) and calls these.
	// It also keeps the frame hidden until the page is drawn with its theme, so opening Freebies doesn't flash.
	if (EMBEDDED) {
		window.freebiesEmbed = {
			hidden() { embedHidden = true; },
			shown() {
				embedHidden = false;
				window.focus();
				refresh();
			}
		};
		requestAnimationFrame(() => {
			try { window.frameElement.dispatchEvent(new Event("freebies-ready")); } catch { /* not ASF-ui's frame */ }
			window.focus();
		});
	}
})();
