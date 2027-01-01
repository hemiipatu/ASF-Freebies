#!/usr/bin/env python3
"""Demo ASF IPC server for the documentation screenshots and for trying the page.

Serves ASF-ui (from an ASF release's www folder) with the Freebies menu script added, as AsfUiMenu does, the Freebies
page from ASFFreebiesPlugin/www, and made-up data for ASF's and the plugin's API: three bots and a handful of invented
games with generated art. Nothing talks to Steam.

Usage: demo_server.py <asf-ui www folder> <ASFFreebiesPlugin/www folder> [port] [ASF version]
"""

import colorsys
import hashlib
import html
import json
import os
import sys
import time
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, unquote, urlparse

UI = os.path.abspath(sys.argv[1])
PAGE = os.path.abspath(sys.argv[2])
PORT = int(sys.argv[3]) if len(sys.argv) > 3 else 18244
ASF_VERSION = sys.argv[4] if len(sys.argv) > 4 else "7.0.1.10"

NOW = int(time.time())
HOUR = 3600
DAY = 24 * HOUR
VERSION = "0"
for line in open(os.path.join(PAGE, "app.js"), encoding="utf-8"):
    if "const PAGE_VERSION" in line:
        VERSION = line.split('"')[1]
        break

# ---------- made-up data ----------

BOTS = [
    {"name": "Alpha", "steam_id": "76561190000000101", "online": True, "nickname": "Alpha"},
    {"name": "Beta", "steam_id": "76561190000000102", "online": True, "nickname": "Beta"},
    {"name": "Gamma", "steam_id": "76561190000000103", "online": False, "nickname": "Gamma"},
]

NO_BASE = "The base game isn't in the library"
RULES_FREE = "Your rules leave out always-free games"
RULES_DEMO = "Your rules leave out demos"

# app ID, sub ID, name, kind, price in pence, ends in seconds (0: never), what happens on Alpha, Beta and Gamma
OFFERS = [
    (4100070, 910070, "Lanternfield", "game", 899, 6 * HOUR + 1300, "queued", "claimed", "queued"),
    (4100010, 910010, "Clockwork Orchard", "game", 1299, 2 * DAY + 4 * HOUR, "claimed", "claimed", "queued"),
    (4100111, 910111, "Tidewater Tales: Harbour Set", "dlc", 699, 4 * DAY + 9 * HOUR, NO_BASE, NO_BASE, NO_BASE),
    (4100100, 910100, "Quiet Orbit", "game", 499, 5 * DAY, "queued", "queued", "queued"),
    (4100060, 910060, "Harbour of Echoes", "game", 1499, 6 * DAY, "queued", "!Not available in this account's country", "queued"),
    (4100021, 910021, "Copperwing Rally: Winter Pack", "dlc", 599, 13 * DAY, "claimed", "queued", NO_BASE),
    (4100080, 0, "Moss & Marble", "free", 0, 0, RULES_FREE, RULES_FREE, RULES_FREE),
    (4100121, 0, "Velvet Circuit Demo", "demo", 0, 0, RULES_DEMO, RULES_DEMO, RULES_DEMO),
]

# app ID, name, kind, price, bot, how long ago, what went wrong (empty: claimed)
HISTORY = [
    (4100010, "Clockwork Orchard", "game", 1299, "Beta", 2 * HOUR, ""),
    (4100010, "Clockwork Orchard", "game", 1299, "Alpha", 2 * HOUR + 60, ""),
    (4100021, "Copperwing Rally: Winter Pack", "dlc", 599, "Alpha", 3 * HOUR, ""),
    (4100070, "Lanternfield", "game", 899, "Beta", 4 * HOUR, ""),
    (4100060, "Harbour of Echoes", "game", 1499, "Beta", 4 * HOUR + 60, "Not available in this account's country"),
    (4100030, "Ember Lane", "game", 749, "Alpha", 3 * DAY, ""),
    (4100040, "Frostline Couriers", "game", 1099, "Alpha", 6 * DAY, ""),
    (4100040, "Frostline Couriers", "game", 1099, "Beta", 6 * DAY + 60, ""),
]
KEPT = {"": (48, 39262), "Alpha": (27, 22114), "Beta": (21, 17148), "Gamma": (0, 0)}

NAMES = {offer[0]: offer[2] for offer in OFFERS} | {entry[0]: entry[1] for entry in HISTORY}

RULES = {"Enabled": True, "Games": True, "Dlc": True, "AlwaysFree": False, "Demos": False, "Playtests": False, "SkipAdult": True,
         "SkipStoreIgnored": True, "MinReview": 0, "Limit": 25, "WaitWhilePlaying": True, "WaitWhileFarming": False, "Notify": True,
         "Collect": False, "CollectionName": "Freebies", "AchievementsCollection": ""}
SOURCES = {"Store": True, "Feed": True, "Community": True, "Keys": False, "CheckMinutes": 30, "Country": "GB"}
OWN_RULES = {}  # bot name -> its own rules
CHANGED = {}  # (bot name, offer key) -> state, from Claim and Skip


def price(pence):
    return f"£{pence / 100:.2f}" if pence else ""


def art(app_id):
    return f"https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/{app_id}/header.jpg"


def offer_key(offer):
    return f"sub/{offer[1]}" if offer[1] else f"app/{offer[0]}"


def state_of(offer, bot_name):
    """(state, reason) as the plugin's Decisions gives them."""
    state = CHANGED.get((bot_name, offer_key(offer))) or offer[6 + [b["name"] for b in BOTS].index(bot_name)]
    if state in ("queued", "claimed"):
        return state, ""
    return ("failed", state[1:]) if state.startswith("!") else ("skipped", state)


def overview():
    bots = []
    for bot in BOTS:
        name = bot["name"]
        busy = name == "Beta"
        bots.append({
            "Name": name, "Connected": bot["online"], "Enabled": True, "OwnRules": name in OWN_RULES, "AccountKnown": bot["online"],
            "Used": {"Alpha": 6, "Beta": 5}.get(name, 0), "Limit": OWN_RULES.get(name, RULES)["Limit"],
            "Pause": "Waiting: the account is in use" if busy else "" if bot["online"] else "Offline", "PauseUntil": 0,
            "Queue": [offer_key(o) for o in OFFERS if state_of(o, name)[0] == "queued"],
        })
    offers = [{
        "Offer": {"Key": offer_key(o), "AppID": o[0], "SubID": o[1], "Name": o[2], "Kind": o[3], "Price": price(o[4]), "PriceMinor": o[4],
                  "Ends": NOW + o[5] if o[5] else 0, "Art": art(o[0]), "Source": "store", "FoundAt": NOW - DAY},
        "Bots": [{"Bot": b["name"], "State": state_of(o, b["name"])[0], "Reason": state_of(o, b["name"])[1], "RetryAt": 0} for b in BOTS],
    } for o in OFFERS]
    keys = [
        {"Title": "Pixel Lighthouse (Steam) Key Giveaway", "Worth": "£6.99", "Url": "https://www.gamerpower.com/", "Art": art(4100090), "Ends": time.strftime("%Y-%m-%d", time.localtime(NOW + 3 * DAY))},
        {"Title": "Granite Gardens (Steam) Key Giveaway", "Worth": "", "Url": "https://www.gamerpower.com/", "Art": art(4100050), "Ends": ""},
    ] if SOURCES["Keys"] else []
    return {
        "Version": VERSION, "DataFolder": "plugins/ASFFreebiesPlugin/data", "AsfUiIntegrated": True, "CanNotify": True,
        "Now": int(time.time()), "LastCheck": NOW - 12 * 60, "NextCheck": NOW + 18 * 60, "Checking": False, "Errors": [], "Bots": bots, "Offers": offers,
        "Keys": keys, "Totals": [{"Bot": bot, "Count": count, "Worth": price(worth)} for bot, (count, worth) in KEPT.items()],
    }


def history(bot_name):
    return [{
        "At": NOW - ago, "Bot": bot, "Key": f"sub/{app_id}", "AppID": app_id, "Name": name, "Kind": kind, "Price": price(pence),
        "PriceMinor": pence, "Art": art(app_id), "Success": not detail, "Detail": detail,
    } for app_id, name, kind, pence, bot, ago, detail in HISTORY if not bot_name or bot == bot_name]


def hue_of(seed):
    return int(hashlib.sha256(str(seed).encode()).hexdigest()[:6], 16) % 360 / 360


def rgb(h, s, v):
    r, g, b = colorsys.hsv_to_rgb(h % 1, s, v)
    return f"#{int(r * 255):02x}{int(g * 255):02x}{int(b * 255):02x}"


def asf_bot(bot):
    farming = bot["name"] == "Beta"
    return {
        "BotName": bot["name"], "Nickname": bot["nickname"], "s_SteamID": bot["steam_id"],
        "AvatarHash": "demo" + bot["name"].lower() if bot["online"] else "",
        "GamesToRedeemInBackgroundCount": 0, "WalletBalance": 0, "WalletBalanceDelayed": 0, "WalletCurrency": 0,
        "HasMobileAuthenticator": True, "RequiredInput": 0, "KeepRunning": True,
        "BotConfig": {"Enabled": True, "Paused": False},
        "IsConnectedAndLoggedOn": bot["online"],
        "CardsFarmer": {
            "Paused": False,
            "GamesToFarm": [{"AppID": 4100040, "GameName": "Frostline Couriers", "CardsRemaining": 3, "HoursPlayed": 1.2}] if farming else [],
            "TimeRemaining": "01:20:00" if farming else "00:00:00",
            "CurrentGamesFarming": [{"AppID": 4100040, "GameName": "Frostline Couriers", "CardsRemaining": 3, "HoursPlayed": 1.2}] if farming else [],
        },
    }


WIKI_COMMANDS = [
    ("2fa [Bots]", "Master", "Generates a temporary 2FA token for given bot instances."),
    ("addlicense [Bots] <Licenses>", "Operator", "Activates given licenses on given bot instances."),
    ("help", "FamilySharing", "Shows help (link to this page)."),
    ("loot [Bots]", "Master", "Sends all LootableTypes Steam community items of given bot instances to the master user."),
    ("pause [Bots]", "Operator", "Permanently pauses automatic cards farming module of given bot instances."),
    ("play [Bots] <AppIDs,GameName>", "Master", "Switches to manual farming, launches given AppIDs on given bot instances."),
    ("redeem [Bots] <Keys>", "Operator", "Redeems given cd-keys or wallet codes on given bot instances."),
    ("resume [Bots]", "FamilySharing", "Resumes automatic farming of given bot instances."),
    ("start [Bots]", "Master", "Starts given bot instances."),
    ("status [Bots]", "FamilySharing", "Prints status of given bot instances."),
    ("stop [Bots]", "Master", "Stops given bot instances."),
    ("version", "FamilySharing", "Prints version of ASF."),
]


def wiki_html():
    rows = "".join(
        f"<tr>\n<td>{html.escape(c)}</td>\n<td>{a}</td>\n<td>{html.escape(d)}</td>\n</tr>\n" for c, a, d in WIKI_COMMANDS
    )
    return (
        '<div class="markdown-body"><div class="markdown-heading"><h2>Commands</h2></div>'
        f"<table><thead><tr><th>Command</th><th>Access</th><th>Description</th></tr></thead><tbody>\n{rows}</tbody></table></div>"
    )


def command_response(command):
    """ASF's answer to a command typed on ASF-ui's Commands page, in the plugin's own wording."""
    words = command.split()
    name = words[0].lower() if words else ""
    bots = [b["name"] for b in BOTS if len(words) > 1 and b["name"].lower() in words[1].lower().split(",")] or [BOTS[0]["name"]]
    lines = []
    for bot in bots:
        if name == "freelist":
            text = ["Free now:"]
            for offer in OFFERS:
                state, reason = state_of(offer, bot)
                if state == "skipped" and offer[3] not in ("game", "dlc"):
                    continue
                ends = time.strftime("%d %B %Y %H:%M", time.localtime(NOW + offer[5])).lstrip("0")
                text.append(f"{offer_key(offer)} {offer[2]} ({price(offer[4])}), ends {ends}: {state}" + (f" - {reason}" if reason else ""))
        elif name == "freequeue":
            text = ["6 of 25 claims used in the last 90 minutes."]
            queue = [offer for offer in OFFERS if state_of(offer, bot)[0] == "queued"]
            text += [f"{place}. {offer[2]} ({offer_key(offer)})" for place, offer in enumerate(queue, 1)]
        else:
            return f"<ASF> {command}"
        lines.append(f"<{bot}> " + "\n".join(text))
    return "\n".join(lines)


# ---------- generated art ----------

EXTRA = {4100050: "Granite Gardens", 4100090: "Pixel Lighthouse"}


def header_svg(app_id):
    name = NAMES.get(app_id, EXTRA.get(app_id, f"App {app_id}"))
    h = hue_of(app_id)
    shapes = []
    for i in range(7):
        seed = int(hashlib.sha256(f"{app_id}-{i}".encode()).hexdigest()[:8], 16)
        x, y, r = seed % 460, (seed >> 9) % 215, 30 + (seed >> 17) % 90
        shapes.append(f'<circle cx="{x}" cy="{y}" r="{r}" fill="{rgb(h + 0.08 * (i % 3), 0.5, 0.95)}" opacity="0.18"/>')
    return f"""<svg xmlns="http://www.w3.org/2000/svg" width="460" height="215" viewBox="0 0 460 215">
<defs><linearGradient id="g" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="{rgb(h, 0.65, 0.55)}"/><stop offset="1" stop-color="{rgb(h + 0.12, 0.75, 0.25)}"/></linearGradient></defs>
<rect width="460" height="215" fill="url(#g)"/>{''.join(shapes)}
<rect x="0" y="150" width="460" height="65" fill="#000" opacity="0.25"/>
<text x="24" y="192" font-family="Georgia, 'DejaVu Serif', serif" font-size="30" font-weight="bold" fill="#fff">{html.escape(name)}</text>
</svg>"""


def avatar_svg(seed):
    h = hue_of(seed)
    letter = seed.replace("demo", "")[:1].upper() or "?"
    return f"""<svg xmlns="http://www.w3.org/2000/svg" width="184" height="184" viewBox="0 0 184 184">
<rect width="184" height="184" fill="{rgb(h, 0.55, 0.6)}"/><text x="92" y="122" text-anchor="middle" font-family="'DejaVu Sans', sans-serif" font-size="96" font-weight="bold" fill="#fff">{letter}</text></svg>"""


# ---------- server ----------

class Handler(SimpleHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def send_body(self, body, content_type, status=200):
        data = body.encode() if isinstance(body, str) else body
        self.send_response(status)
        self.send_header("Content-Type", content_type)
        self.send_header("Content-Length", str(len(data)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(data)

    def send_result(self, result, success=True, message="OK", status=200):
        self.send_body(json.dumps({"Success": success, "Message": message, "Result": result}), "application/json", status)

    def body_json(self):
        length = int(self.headers.get("Content-Length") or 0)
        try:
            return json.loads(self.rfile.read(length) or b"{}")
        except ValueError:
            return {}

    def freebies_api(self, method, name, query):
        body = self.body_json() if method == "POST" else {}
        bot = body.get("Bot") or (query.get("bot") or [""])[0]
        if name == "":
            return self.send_result(overview())
        if name == "history":
            return self.send_result(history(bot))
        if name == "rules":
            if method == "POST" and bot:
                if body.get("Rules"):
                    OWN_RULES[bot] = body["Rules"]
                else:
                    OWN_RULES.pop(bot, None)
            elif body.get("Rules"):
                RULES.update(body["Rules"])
            SOURCES.update(body.get("Sources") or {})
            return self.send_result({"Own": bot in OWN_RULES, "Rules": OWN_RULES.get(bot, RULES), "Sources": SOURCES})
        if name in ("claim", "skip"):
            for target in [bot] if bot else [b["name"] for b in BOTS]:
                offer = next(o for o in OFFERS if offer_key(o) == body["Key"])
                if state_of(offer, target)[0] != "claimed":
                    CHANGED[(target, body["Key"])] = "queued" if name == "claim" else "You skipped it"
            return self.send_result(None, message="Queued first." if name == "claim" else "Skipped.")
        return self.send_result(None, message="Checked: nothing new." if name == "check" else "Pixel Lighthouse is queued.")

    def asf_api(self, method, path):
        if path == "asf":
            return self.send_result({"Version": ASF_VERSION, "BuildVariant": "win-x64", "CanUpdate": False, "MemoryUsage": 96000, "ProcessStartTime": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime(NOW - 3 * DAY - 7200)), "Service": False, "GlobalConfig": {"UpdateChannel": 1, "s_SteamOwnerID": "0", "Headless": False}})
        if path.startswith("bot/"):
            return self.send_result({b["name"]: asf_bot(b) for b in BOTS})
        if path == "command":
            return self.send_result(command_response(self.body_json().get("Command", "")))
        if path.startswith("www/github/release"):
            return self.send_result({"Version": ASF_VERSION, "ReleasedAt": "2026-11-01T00:00:00Z", "ChangelogHTML": "", "Stable": True})
        if path.startswith("www/github/wiki/page/"):
            return self.send_result(wiki_html())
        if path.startswith("www/github/wiki/history/"):
            return self.send_result({})
        if path.startswith("ipc/bans"):
            return self.send_result([])
        if path.startswith("plugins"):
            return self.send_result([{"Name": "FreebiesPlugin", "Version": VERSION}])
        return self.send_result({})

    def route(self, method):
        url = urlparse(self.path)
        path = unquote(url.path)
        lower = path.lower()
        if lower == "/api/freebies" or lower.startswith("/api/freebies/"):
            return self.freebies_api(method, lower[len("/api/freebies"):].strip("/"), parse_qs(url.query))
        if lower.startswith("/api/"):
            return self.asf_api(method, lower[len("/api/"):])
        if lower.startswith("/demo/header/"):
            return self.send_body(header_svg(int(path.split("/")[3])), "image/svg+xml")
        if lower.startswith("/demo/avatar/"):
            return self.send_body(avatar_svg(path.split("/")[3]), "image/svg+xml")
        if lower.startswith("/freebies/"):
            file = os.path.join(PAGE, path[len("/freebies/"):] or "index.html")
        else:
            file = os.path.join(UI, path.lstrip("/"))
            if not os.path.isfile(file):
                file = os.path.join(UI, "index.html")
        file = os.path.abspath(file)
        if not (file.startswith(PAGE + os.sep) or file.startswith(UI + os.sep)) or not os.path.isfile(file):
            return self.send_body("Not found", "text/plain", 404)
        with open(file, "rb") as handle:
            data = handle.read()
        if file == os.path.join(UI, "index.html"):
            tag = f'<!-- ASFFreebiesPlugin menu --><script src="/Freebies/asf-ui-menu.js?v={VERSION}" defer></script>'.encode()
            data = data.replace(b"</body>", tag + b"</body>")
        types = {".html": "text/html", ".js": "application/javascript", ".css": "text/css", ".json": "application/json", ".png": "image/png", ".jpg": "image/jpeg", ".svg": "image/svg+xml", ".woff2": "font/woff2"}
        return self.send_body(data, types.get(os.path.splitext(file)[1], "application/octet-stream"))

    def do_GET(self):
        self.route("GET")

    def do_POST(self):
        self.route("POST")


if __name__ == "__main__":
    print(f"Demo ASF on http://127.0.0.1:{PORT}/", flush=True)
    ThreadingHTTPServer(("127.0.0.1", PORT), Handler).serve_forever()
