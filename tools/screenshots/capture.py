#!/usr/bin/env python3
"""Takes the documentation screenshots from the demo server (demo_server.py) with Playwright: the ones the README and
installation guide use, then the gallery (docs/GALLERY.md) in <output folder>/gallery.

With "dark", it takes the same pictures in dark mode instead, for pages that match the reader's theme.

Usage: capture.py <base URL> <output folder> [dark]
"""

import json
import os
import re
import sys

from playwright.sync_api import sync_playwright

BASE = sys.argv[1].rstrip("/")
OUT = sys.argv[2]
DARK = "dark" in sys.argv[3:]
VIEWPORT = {"width": 1280, "height": 800}

# Steam's CDN addresses the pages use, served from the demo server instead
ART = re.compile(r"https://[a-z.]*steamstatic\.com/.*?/apps/(\d+)/header\.jpg")
AVATAR = re.compile(r"https://avatars\.[a-z.]*steamstatic\.com/([a-z0-9]+)_full\.jpg")


def route_steam(context):
    # Anything outside the demo server (fonts, analytics) is cut off, so nothing real is fetched. Registered first:
    # Playwright tries the most recently added route first, so the art and avatar routes below take precedence.
    context.route(re.compile(r"^https?://(?!127\.0\.0\.1).*"), lambda route: route.abort())

    def serve(route, url):
        route.fulfill(response=route.fetch(url=url))

    def art(route):
        serve(route, f"{BASE}/demo/header/{ART.match(route.request.url).group(1)}")

    def avatar(route):
        serve(route, f"{BASE}/demo/avatar/{AVATAR.match(route.request.url).group(1)}")

    context.route(ART, art)
    context.route(AVATAR, avatar)


def shot(page, name, **options):
    path = f"{OUT}/{name}.png"
    os.makedirs(os.path.dirname(path), exist_ok=True)
    page.screenshot(path=path, **options)
    print(path)


def settle(page, ms=600):
    page.wait_for_load_state("networkidle")
    page.wait_for_timeout(ms)


def new_context(browser, theme="blue", dark=DARK, viewport=None, scale=1, mobile=False):
    """A fresh browser profile with ASF-ui's theme and dark mode set, as ASF-ui's UI Config saves them."""
    context = browser.new_context(
        viewport=viewport or VIEWPORT, device_scale_factor=scale, is_mobile=mobile, has_touch=mobile,
        color_scheme="dark" if dark else "light", locale="en-GB",
    )
    settings = {"asf-ui:first-time": "false", "asf-ui:layout:theme": json.dumps(theme), "asf-ui:layout:dark-mode": json.dumps(dark)}
    context.add_init_script(f"try {{ for (const [k, v] of Object.entries({json.dumps(settings)})) localStorage.setItem(k, v); }} catch {{}}")
    route_steam(context)
    return context


def open_page(context, tab=None):
    page = context.new_page()
    page.goto(f"{BASE}/bots#freebies")
    page.wait_for_selector("#freebies-embed iframe")
    frame = page.frame_locator("#freebies-embed iframe")
    frame.locator("#offers > *").first.wait_for()
    if tab:
        frame.locator(f"[data-tab={tab}]").click()
    settle(page, 1000)
    return page, frame


def full(page, frame, name):
    """The whole page of a tab, however long: the window grows to fit it."""
    height = frame.locator("body").evaluate("body => body.scrollHeight")
    size = page.viewport_size
    page.set_viewport_size({"width": size["width"], "height": max(size["height"], height + 130)})
    settle(page, 500)
    shot(page, name)
    page.set_viewport_size(size)


def docs(browser):
    context = new_context(browser)
    page, frame = open_page(context)
    shot(page, "free-now")
    frame.locator("[data-tab=queue]").click()
    settle(page)
    full(page, frame, "queue")
    frame.locator("[data-tab=history]").click()
    settle(page)
    full(page, frame, "history")
    frame.locator("[data-tab=rules]").click()
    settle(page)
    full(page, frame, "rules")

    # ASF-ui's Commands page completing a command
    page.goto(f"{BASE}/commands")
    terminal = page.locator(".terminal__input:not(.terminal__input--autocomplete)")
    terminal.wait_for()
    settle(page, 800)
    for command in ("freelist Alpha",):
        terminal.type(command)
        terminal.press("Enter")
        page.wait_for_timeout(300)
    terminal.type("freeclaim Alpha ")
    page.locator(".freebies-matches__item").first.wait_for()
    page.wait_for_timeout(300)
    shot(page, "commands")
    context.close()


def gallery(browser):
    if not DARK:
        context = new_context(browser, dark=True)
        page, frame = open_page(context)
        shot(page, "gallery/dark-free-now")
        frame.locator("[data-tab=rules]").click()
        settle(page)
        full(page, frame, "gallery/dark-rules")
        context.close()

    context = new_context(browser, theme="purple")
    page, frame = open_page(context, "queue")
    shot(page, "gallery/theme-purple")
    context.close()

    context = new_context(browser)
    page, frame = open_page(context)
    frame.locator("[data-show=skipped]").click()
    settle(page, 800)
    shot(page, "gallery/skipped")

    # One bot with rules of its own
    frame.locator("#bot").select_option("Beta")
    frame.locator("[data-tab=rules]").click()
    settle(page)
    frame.locator("#own").click()
    settle(page, 4500)
    full(page, frame, "gallery/own-rules")

    # Key giveaways on other sites, switched on in Rules
    page.request.post(f"{BASE}/Api/Freebies/Rules", data={"Sources": {"Keys": True}})
    page.close()
    page, frame = open_page(context)
    frame.locator("#keys-list > *").first.wait_for()
    full(page, frame, "gallery/keys")
    page.request.post(f"{BASE}/Api/Freebies/Rules", data={"Bot": "Beta", "Rules": None, "Sources": {"Keys": False}})
    context.close()

    context = new_context(browser, viewport={"width": 390, "height": 844}, scale=2, mobile=True)
    page, frame = open_page(context)
    for tab in ("now", "queue", "history", "rules"):
        frame.locator(f"[data-tab={tab}]").click()
        settle(page, 700)
        shot(page, f"gallery/phone-{tab}")
        overflow = frame.locator("html").evaluate("root => root.scrollWidth - root.clientWidth")
        if overflow > 0:
            sys.exit(f"the {tab} tab is {overflow}px wider than a phone's screen")
    context.close()


def main():
    with sync_playwright() as playwright:
        # CHROMIUM: use this browser instead of the one Playwright installs
        browser = playwright.chromium.launch(executable_path=os.environ.get("CHROMIUM") or None)
        docs(browser)
        gallery(browser)
        browser.close()


if __name__ == "__main__":
    main()
