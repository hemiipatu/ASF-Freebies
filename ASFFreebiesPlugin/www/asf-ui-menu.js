"use strict";

// Contains the Font Awesome Free "gift" icon (Fonticons, Inc., CC BY 4.0). See THIRD-PARTY-NOTICES.md.
// Loaded into ASF-ui's page by ASFFreebiesPlugin. Adds:
//  - a "Freebies" entry in the side menu that shows the page inside ASF-ui's content area (URL hash #freebies)
//  - its commands in the Commands page's Tab autocomplete, "help <command>" and "commands" list
// Works beside ASF-SAM's script: each only reacts to its own hash and treats the other's entry as any other page.
// Everything is best effort: if ASF-ui's markup isn't what we expect, nothing is changed.
(() => {
	const LINK_ID = "freebies-asf-menu-link";
	const EMBED_ID = "freebies-embed";
	const STYLE_ID = "freebies-embed-style";
	const ACTIVE_CLASS = "freebies-embedded";
	const HIDDEN_CLASS = "freebies-embed--hidden";

	// Font Awesome 6 "gift" (solid), the icon family ASF-ui uses
	const GIFT = "M190.5 68.8L225.3 128l-1.3 0-72 0c-22.1 0-40-17.9-40-40s17.9-40 40-40l2.2 0c14.9 0 28.8 7.9 36.3 20.8zM64 88c0 14.4 3.5 28 9.6 40L32 128c-17.7 0-32 14.3-32 32l0 64c0 17.7 14.3 32 32 32l448 0c17.7 0 32-14.3 32-32l0-64c0-17.7-14.3-32-32-32l-41.6 0c6.1-12 9.6-25.6 9.6-40c0-48.6-39.4-88-88-88l-2.2 0c-31.9 0-61.5 16.9-77.7 44.4L256 85.5l-24.1-41C215.7 16.9 186.1 0 154.2 0L152 0C103.4 0 64 39.4 64 88zm336 0c0 22.1-17.9 40-40 40l-72 0-1.3 0 34.8-59.2C329.1 55.9 342.9 48 357.8 48l2.2 0c22.1 0 40 17.9 40 40zM32 288l0 176c0 26.5 21.5 48 48 48l144 0 0-224L32 288zM288 512l144 0c26.5 0 48-21.5 48-48l0-176-192 0 0 224z";

	const basePath = () => {
		const base = typeof window.__BASE_PATH__ === "string" ? window.__BASE_PATH__ : "/";
		return base.endsWith("/") ? base : base + "/";
	};

	// ---------- routing: #freebies on top of whatever ASF-ui page is open ----------
	const isOurs = () => location.hash === "#freebies";

	// Set while leaving Freebies for another ASF-ui page: Freebies hides at once, before ASF-ui's router changes the URL
	let leavingFrom = null;
	const showing = () => (leavingFrom !== null && leavingFrom === location.href ? false : isOurs());

	function openPage() {
		leavingFrom = null;
		const hash = "#freebies";
		if (location.hash !== hash) {
			history.pushState(history.state, "", location.pathname + location.search + hash);
			// Tell ASF-ui's router about the new URL, as the browser does on Back: it then knows its URL, and picking
			// the page Freebies is open over is a navigation for it (its own entry), not a rewrite of its entry
			window.dispatchEvent(new PopStateEvent("popstate", { state: history.state }));
		}
		sync();
	}

	// Another ASF-ui page was picked while Freebies shows: hide Freebies at once and let ASF-ui's router add its entry.
	// The history entry is left as it is, so Back returns to Freebies.
	function closePage() {
		if (!isOurs()) return;
		leavingFrom = location.href;
		sync();
	}

	// ---------- embedded view ----------
	// The Freebies frame lives in our own element on <body>, outside ASF-ui's Vue tree, so ASF-ui re-renders
	// (theme colour, navigation toggle, boxed layout, dark mode) can't move or duplicate it. It is positioned
	// over ASF-ui's content area, and the page underneath is hidden with a class on <html>, which Vue never touches.
	function ensureStyle() {
		if (document.getElementById(STYLE_ID)) return;
		const style = document.createElement("style");
		style.id = STYLE_ID;
		style.textContent = `
			html.${ACTIVE_CLASS} .app .content > main { visibility: hidden !important; }
			#${EMBED_ID} { position: fixed; z-index: 20; display: flex; background: var(--color-background); }
			#${EMBED_ID} iframe { flex: 1; width: 100%; height: 100%; border: 0; background: none; }
			#${EMBED_ID}.${HIDDEN_CLASS} { display: none; }
			html.${ACTIVE_CLASS} .navigation-link--active:not(#${LINK_ID}) { background: none; border-left-color: transparent; }
			#${LINK_ID}.freebies-active { border-left-color: var(--color-theme); background: var(--color-navigation-dark); color: var(--color-text); }
		`;
		document.head.appendChild(style);
	}

	// Rectangle of ASF-ui's page area: inside .content's padding (which makes room for the header and side menu),
	// above its footer, and clipped to the window
	function contentRect() {
		const content = document.querySelector(".app .content");
		if (!content) return null;
		const box = content.getBoundingClientRect();
		const css = getComputedStyle(content);
		const left = Math.max(0, box.left + parseFloat(css.paddingLeft || "0"));
		const top = Math.max(0, box.top + parseFloat(css.paddingTop || "0"));
		const right = Math.min(window.innerWidth, box.right - parseFloat(css.paddingRight || "0"));
		const footer = content.lastElementChild && content.lastElementChild.tagName !== "MAIN" ? content.lastElementChild : null;
		const footerTop = footer ? footer.getBoundingClientRect().top : box.bottom;
		const bottom = Math.min(window.innerHeight, footerTop);
		return { left, top, width: Math.max(0, right - left), height: Math.max(0, bottom - top) };
	}

	function position() {
		const embed = document.getElementById(EMBED_ID);
		if (!embed) return;
		const rect = contentRect();
		if (!rect) return;
		const style = embed.style;
		const next = { left: `${rect.left}px`, top: `${rect.top}px`, width: `${rect.width}px`, height: `${rect.height}px` };
		for (const [key, value] of Object.entries(next)) {
			if (style[key] !== value) style[key] = value;
		}
	}

	// Our element sits on <body>, outside .app, where ASF-ui's dark mode doesn't reach its colour tokens:
	// take the page colour and colour scheme from .app itself, so the area behind the frame matches ASF-ui
	function matchTheme(embed) {
		const app = document.querySelector(".app");
		if (!app) return;
		const css = getComputedStyle(app);
		const background = css.getPropertyValue("--color-background").trim() || css.backgroundColor;
		if (embed.style.background !== background) embed.style.background = background;
		if (embed.style.colorScheme !== css.colorScheme) embed.style.colorScheme = css.colorScheme;
	}

	// Keep the frame hidden while it loads: until the Freebies page is drawn, a browser fills the frame with a light
	// canvas (white flash). The page says when it's ready (app.js), and the load event is a fallback.
	function loadFrame(frame, src) {
		frame.style.visibility = "hidden";
		const show = () => { frame.style.visibility = ""; };
		frame.addEventListener("freebies-ready", show, { once: true });
		frame.addEventListener("load", show, { once: true });
		frame.src = src;
	}

	// The Freebies page's own hooks (app.js), once it has loaded; null while it's loading or if it's another page
	function embeddedPage(embed) {
		try {
			const page = embed.firstChild.contentWindow.freebiesEmbed;
			return page && typeof page.shown === "function" ? page : null;
		} catch {
			return null;
		}
	}

	// Leaving Freebies only hides it: the page stays loaded (tab, scroll), so coming back is instant
	function hideEmbed(embed) {
		if (embed.classList.contains(HIDDEN_CLASS)) return;
		embed.classList.add(HIDDEN_CLASS);
		const page = embeddedPage(embed);
		if (page) page.hidden();
	}

	function sync() {
		const target = showing();
		const link = document.getElementById(LINK_ID);
		let embed = document.getElementById(EMBED_ID);

		if (!target || !document.querySelector(".app .content")) {
			if (embed) {
				// ASF-ui's content area gone (it re-rendered without one): drop the page and start fresh next time
				if (document.querySelector(".app .content")) hideEmbed(embed);
				else embed.remove();
			}
			document.documentElement.classList.remove(ACTIVE_CLASS);
			if (link) link.classList.remove("freebies-active");
			return;
		}

		ensureStyle();
		const src = `${basePath()}Freebies/?embedded=1`;

		if (!embed) {
			embed = document.createElement("div");
			embed.id = EMBED_ID;
			const frame = document.createElement("iframe");
			frame.title = "Freebies";
			embed.appendChild(frame);
			loadFrame(frame, src);
			document.body.appendChild(embed);
		} else {
			const wasHidden = embed.classList.contains(HIDDEN_CLASS);
			embed.classList.remove(HIDDEN_CLASS);
			const page = embeddedPage(embed);
			if (wasHidden && page) page.shown();
		}
		matchTheme(embed);

		document.documentElement.classList.add(ACTIVE_CLASS);
		if (link && !link.classList.contains("freebies-active")) link.classList.add("freebies-active");
		position();
	}

	// ---------- side menu entry ----------
	function setIcon(svg) {
		if (!svg) return;
		svg.setAttribute("viewBox", "0 0 512 512");
		svg.setAttribute("data-icon", "gift");
		const path = svg.querySelector("path");
		if (path) path.setAttribute("d", GIFT);
	}

	function addMenuLink() {
		if (document.getElementById(LINK_ID)) return;
		const template = document.querySelector(".side-navigation .navigation-category .navigation-link");
		if (!template || !template.parentElement) return;

		const link = template.cloneNode(true); // listeners aren't cloned
		link.id = LINK_ID;
		link.setAttribute("href", `${basePath()}Freebies/`);
		link.classList.remove("navigation-link--active", "router-link-active", "router-link-exact-active");
		link.removeAttribute("aria-current");
		link.removeAttribute("title");
		link.setAttribute("aria-label", "Freebies (free Steam games)");
		const name = link.querySelector(".navigation-link__name");
		if (name) name.textContent = "Freebies";
		setIcon(link.querySelector(".navigation-link__icon svg"));
		link.addEventListener("click", (event) => {
			// Ctrl/middle click still opens the standalone page in a new tab
			if (event.ctrlKey || event.metaKey || event.shiftKey || event.button !== 0) return;
			event.preventDefault();
			openPage();
		});
		template.parentElement.appendChild(link);
		if (isOurs()) link.classList.add("freebies-active");
	}

	// ---------- Commands page autocomplete ----------
	// ASF-ui builds its command list from the wiki's Commands table (asfCommands on the Commands page component,
	// "command" holding the name and parameters as in the wiki). [Bots] also gets ASF-ui's bot name completion.
	const FREEBIES_COMMANDS = [
		{ command: "freehelp", access: "FamilySharing", description: "Lists ASF-Freebies' commands." },
		{ command: "freelist [Bots]", access: "Master", description: "Lists offers that are free now and what happens to each for the given bot instances." },
		{ command: "freequeue [Bots]", access: "Master", description: "Shows what the given bot instances will claim, and whether they are waiting." },
		{ command: "freeclaim [Bots] <IDs>", access: "Master", description: "Claims listed offers first for the given bot instances, whatever the rules say. IDs are AppIDs or sub/ID, separated by commas." },
		{ command: "freeadd [Bots] <IDs>", access: "Master", description: "Adds free games by AppID, sub/ID or store link and queues them for the given bot instances." },
		{ command: "freeskip [Bots] <IDs>", access: "Master", description: "Leaves listed offers out for the given bot instances." },
		{ command: "freehistory [Bots] [Count]", access: "Master", description: "Shows what the given bot instances claimed, latest first." },
		{ command: "freecheck", access: "Master", description: "Looks for new offers now." },
	];
	const isOurCommand = (entry) => entry && typeof entry.command === "string" && entry.command.split(" ")[0] === "freehelp";

	// The Commands page component: the Vue 2 instance on its <main>, or a component sharing that element
	// (a wrapper such as <transition> takes over __vue__)
	function commandsComponent(element) {
		let vm = element.__vue__;
		for (let depth = 0; vm && depth < 5; depth++) {
			if (vm.$data && Array.isArray(vm.$data.asfCommands)) return vm;
			vm = (vm.$children || []).find((child) => child.$el === element);
		}
		return null;
	}

	// Watch the list rather than add once: it starts empty and is replaced when ASF-ui has read the wiki (from its
	// cache, or a fresh download when the cache has expired), so its commands are added back every time.
	// Only the page's copy changes: ASF-ui's cache of the wiki stays as it is.
	const watched = new WeakSet();
	function addCommands() {
		const element = document.querySelector(".app main.commands");
		if (!element) return;
		const vm = commandsComponent(element);
		if (!vm || watched.has(vm) || typeof vm.$watch !== "function") return;
		watched.add(vm);
		vm.$watch("asfCommands", (list) => {
			if (Array.isArray(list) && !list.some(isOurCommand)) vm.asfCommands = list.concat(FREEBIES_COMMANDS);
		}, { immediate: true });
	}

	// Any other side-menu click leaves the Freebies view (ASF-ui may not change the URL if it's already on that page)
	document.addEventListener("click", (event) => {
		const other = event.target.closest && event.target.closest(".side-navigation a, .side-menu a, .app-header a");
		if (other && other.id !== LINK_ID && isOurs()) closePage();
	}, true);

	// A new URL (Back, Forward, ASF-ui's router) says again whether Freebies shows
	const urlChanged = () => {
		leavingFrom = null;
		sync();
	};
	window.addEventListener("popstate", urlChanged);
	window.addEventListener("hashchange", urlChanged);

	// ASF-ui's router changes the URL without events we can hook, and re-renders the menu and cards; keep up with both
	// Both checks pause while the browser tab is hidden (nothing changes on screen then) and run once on return.
	let lastUrl = location.href;
	const checkUrl = () => {
		if (location.href !== lastUrl) {
			lastUrl = location.href;
			urlChanged();
		}
	};
	setInterval(() => {
		if (!document.hidden) checkUrl();
	}, 250);

	// Idle safety net for layout changes we didn't hear about (frame-by-frame tracking handles animations)
	const checkLayout = () => {
		if (isOurs() && !tracking) position();
	};
	setInterval(() => {
		if (!document.hidden) checkLayout();
	}, 1000);

	document.addEventListener("visibilitychange", () => {
		if (document.hidden) return;
		checkUrl();
		checkLayout();
	});

	// Follow ASF-ui's own animations frame by frame (the side menu slides over .3s), so the Freebies view moves
	// together with the navigation instead of jumping after it
	let trackUntil = 0;
	let tracking = false;
	function track(ms) {
		if (!isOurs()) return;
		trackUntil = Math.max(trackUntil, performance.now() + ms);
		if (tracking) return;
		tracking = true;
		const step = () => {
			position();
			if (performance.now() < trackUntil) {
				requestAnimationFrame(step);
			} else {
				tracking = false;
			}
		};
		requestAnimationFrame(step);
	}

	window.addEventListener("resize", () => track(100));
	document.addEventListener("transitionrun", () => track(700), true);
	document.addEventListener("transitionend", () => track(50), true);
	// Navigation toggle, boxed layout and theme change switch classes on ASF-ui's root before animating
	// (ignore our own frame, or moving the frame would keep re-triggering this)
	new MutationObserver((mutations) => {
		for (const mutation of mutations) {
			const target = mutation.target;
			if (target.id === EMBED_ID || (target.closest && target.closest(`#${EMBED_ID}`))) continue;
			track(700);
			return;
		}
	}).observe(document.body, { attributes: true, attributeFilter: ["class", "style"], subtree: true });
	if (typeof ResizeObserver === "function") {
		new ResizeObserver(position).observe(document.documentElement);
	}

	let scheduled = false;
	new MutationObserver(() => {
		if (scheduled) return;
		scheduled = true;
		requestAnimationFrame(() => {
			scheduled = false;
			try {
				addMenuLink();
				addCommands();
				if (isOurs()) sync();
			} catch { /* leave ASF-ui alone */ }
		});
	}).observe(document.documentElement, { childList: true, subtree: true });

	try {
		addMenuLink();
		addCommands();
		sync();
	} catch { /* leave ASF-ui alone */ }
})();
