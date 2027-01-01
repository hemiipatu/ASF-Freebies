# ASF-Freebies

> Finds free-to-keep Steam games and DLC and claims them for your ArchiSteamFarm bots, from a page built into ASF's own web interface.

![GitHub issues](https://img.shields.io/github/issues/hemiipatu/ASF-Freebies?style=for-the-badge)
![GitHub closed issues](https://img.shields.io/github/issues-closed/hemiipatu/ASF-Freebies?style=for-the-badge)
[![License: GPL v3](https://img.shields.io/badge/license-gplv3-blue.svg?style=for-the-badge)](https://www.gnu.org/licenses/gpl-3.0)
[![Maintenance](https://img.shields.io/badge/maintained%3f-yes-green.svg?style=for-the-badge)](https://github.com/hemiipatu/ASF-Freebies/graphs/commit-activity)
![ASF 7.0.1.10](https://img.shields.io/badge/asf-7.0.1.10-367fa9.svg?style=for-the-badge)
![GitHub contributors](https://img.shields.io/github/contributors/hemiipatu/ASF-Freebies?style=for-the-badge)
![GitHub commit activity](https://img.shields.io/github/commit-activity/m/hemiipatu/ASF-Freebies?style=for-the-badge)
[![CI](https://img.shields.io/github/actions/workflow/status/hemiipatu/ASF-Freebies/ci.yml?branch=master&label=ci&style=for-the-badge)](https://github.com/hemiipatu/ASF-Freebies/actions/workflows/ci.yml)

## 📋 Overview

**ASF-Freebies** is an [ArchiSteamFarm](https://github.com/JustArchiNET/ArchiSteamFarm) (ASF) plugin that watches Steam for
paid games and DLC that are free to keep for a while, and adds them to your bots' libraries before the offer ends. You
choose what counts in **Rules**; everything else is listed with the reason it was skipped, one click away from being claimed.
It looks and behaves like the rest of ASF's web interface, and works beside
[ASF-SAM](https://github.com/hemiipatu/ASF-SAM): each has its own entry in the menu.

![The Freebies page inside ASF-ui: claims used in this window, what has been kept so far, and cards for each free offer with its art, time left, normal price, state and Claim now](docs/images/free-now.png)

More screenshots, including dark mode, phones and skipped offers, are in the [Gallery](docs/GALLERY.md).

### What It Does

1. **Finds offers** in the Steam store, Steam's own change feed and a community list, and checks each one with Steam's store before anything is claimed
2. **Claims by your rules**: giveaways of paid games and DLC to start with; always-free games, demos and playtests if you want them; per bot if you like
3. **Stays under Steam's limit** of about 30 claims in 90 minutes, takes the offers that end soonest first, and waits while you play on the account
4. **Says why**: every skipped or failed offer has a plain reason, and **Claim anyway** overrides the rules
5. **Adds chat and console commands** (`freelist`, `freeclaim`, `freeadd` and more), with matches as you type in ASF-ui
6. **Fits ASF's side menu**: one group is open at a time, and the statistics always stay in view. **UI Config** can open ASF on Freebies (**Default page**) and list it inside the **Plugins** entry (**Plugin pages**)

## ⚙️ Requirements

### Which version do I need?

Each release has one zip per ASF version: `ASFFreebiesPlugin-<version>-ASF-<ASF version>.zip`. Take the one whose name ends
in your ASF version. The first number of the zip's version is the ASF major version it's built for (7.x.x.x for ASF 7,
6.x.x.x for ASF 6), and it only goes up when that zip changes; the release's own number (`v0.8.0.<n>`) goes up on every
release. ASF's plugin updater picks the right zip by itself, including when ASF updates from 6 to 7, and skips a zip
whose version you already have.

| Your ASF | Zip | Built from |
| :--- | :--- | :--- |
| 7.0.1.10 | `ASFFreebiesPlugin-7.x.x.x-ASF-7.0.1.10.zip` (7.0.0.12 up to 7.1.0.7) | `master` |
| 6.3.11.7 | `ASFFreebiesPlugin-6.x.x.x-ASF-6.3.11.7.zip` | `asf-v6` (fixes only) |

Both are in the [latest release](https://github.com/hemiipatu/ASF-Freebies/releases/latest).

### ArchiSteamFarm

- **ASF 7.0.1.10**, the Windows build (`ASF-win-x64`) or the generic build. The plugin is built for this exact version (for ASF 6.3.11.7, use 6.x: see [Which version do I need?](#which-version-do-i-need))
- **ASF's IPC enabled** (the default, on port 1242) for the web page
- **Bots logged in to Steam** to claim with. Steam treats an account that never spent money as limited, and may refuse it some offers
- **Internet access** to Steam, and to GitHub for the community list
- **A writable plugin folder** for rules and history (or `%LOCALAPPDATA%` is used instead)

## 🚀 Quick Start

For detailed platform-specific installation steps, see the [Installation Guide](docs/INSTALLATION_GUIDE.md).

1. **Download** the zip for your ASF version (`ASFFreebiesPlugin-<version>-ASF-7.0.1.10.zip` for ASF 7) from the
   [latest release](https://github.com/hemiipatu/ASF-Freebies/releases/latest), or [build it](#%EF%B8%8F-building).
2. **Stop ASF.**
3. **Extract the zip into `plugins\ASFFreebiesPlugin\`** in ASF's folder.
4. **Start ASF.** The log shows `FreebiesPlugin 7.1.0.9 loaded`.
5. **Open ASF's web interface** (`http://localhost:1242/`), press **Ctrl+F5** once, and choose **Freebies** in the side menu.

> ⚠️ Claiming starts by itself about half a minute after ASF does, for giveaways of paid games and DLC. To look around
> first, set `"Enabled"` to `false` as shown in [Configuration](#%EF%B8%8F-configuration) before starting ASF.

### Usage

| Task | How |
|------|-----|
| See what is free now | **Free now**: **Matches rules** is what your bots take, **Skipped** says why the rest is left out |
| Claim something the rules leave out | **Claim anyway** on its card. It goes to the front of the queue |
| Add a game yourself | Type an AppID, `sub/ID` or store link and choose **Add** |
| See what comes next | **Queue**: each bot's order, and what it is waiting for. **✕** skips an offer |
| See what was claimed | **History**, with the normal price of each. The header adds up what you kept |
| Change what is claimed | **Rules**; changes are saved at once |
| Give one bot its own rules | Pick the bot at the top, then **Own rules** in **Rules** |
| Look for offers now | **Check now** |

### Commands

All commands but `freehelp` need **Master** access. Without `[Bots]` a command acts on the bot that received it.

| Command | What it does |
|---------|--------------|
| `freehelp` | Lists the commands |
| `freelist [Bots]` | Offers that are free now, and what happens to each |
| `freequeue [Bots]` | What will be claimed, in order, and what it is waiting for |
| `freeclaim [Bots] <IDs>` | Claims listed offers first, whatever the rules say |
| `freeadd [Bots] <IDs>` | Adds free games by AppID, `sub/ID` or store link |
| `freeskip [Bots] <IDs>` | Leaves listed offers out |
| `freehistory [Bots] [Count]` | What was claimed, latest first |
| `freecollections [Bots]` | The library's collections, and how many games each has |
| `freecollect [Bots] <AppIDs>` | Adds games you already have to the collections named in **Rules** |
| `freerepair [Bots]` | Repairs collections saved by version 7.1.0.1, which the Steam app can't read |
| `freecheck` | Looks for new offers now |

IDs are separated by commas: `freeclaim Alpha 440,sub/12345`.

On ASF-ui's **Commands** page, matches show under the input as you type: commands, bots, and offers by ID or name for
`freeclaim`, `freeskip` and `freecollect`. **Tab** takes the first, a click takes any and **Esc** hides them. The
parameters show as a hint, and `help <command>` describes a command.

![ASF-ui's Commands page: freelist Alpha lists offers, and a freeclaim command being typed shows the offers Alpha can claim under it](docs/images/commands.png)

## 🏗️ Architecture Diagram

```
Steam store search    Steam change feed    Community list    Add / freeadd
        └──────────────────────┴──────────────────┴─────────────────┘
                                  ↓
              Steam's store says what each one is, its normal price,
                  whether it is free to keep, and until when
                                  ↓
        Rules, for each bot: owned? wanted? base game there? → reason, or
                                  ↓
          Queue: asked for first, then what ends soonest, under the limit
                                  ↓
              ASF claims it over the bot's connection to Steam
                                  ↓
                  History, and a Steam message to you
```

## 📁 Directory Structure

```
ASF-Freebies/
├── .github/                            (Issue forms, pull request template, CI and automation)
├── ArchiSteamFarm/                     (Git submodule: the ASF release the plugin is built for)
├── ASFFreebiesPlugin/
│   ├── Api/                            (The page's API, /Api/Freebies)
│   ├── Core/                           (Offers, rules, queue order, pace and Steam's answers)
│   ├── www/                            (The page and the ASF-ui menu script)
│   ├── Engine.cs                       (Checks sources and works through each bot's queue)
│   └── FreebiesPlugin*.cs              (ASF entry points, commands and updates)
├── ASFFreebiesPlugin.Tests/            (Tests for Core, the menu and updates)
├── docs/                               (Installation guide, gallery, design notes and screenshots)
├── LICENSES/                           (Licence texts of third-party work)
├── tools/                              (Packaging, trim check and screenshots)
├── CONTRIBUTING.md
├── LICENSE
├── README.md
├── SECURITY.md
└── THIRD-PARTY-NOTICES.md
```

## 🧩 Components

### 1. **Sources** - where offers come from

| Source | Finds | On at first |
|--------|-------|-------------|
| Steam store | Everything the store lists at 100% off | Yes |
| Steam change feed | Free packages as Steam publishes them, also ones the store search doesn't list | Yes |
| Community list ([ASFinfo](https://gist.github.com/C4illin/e8c5cf365d816f2640242bf01d8d3675)) | Free games found by other players | Yes |
| [GamerPower](https://www.gamerpower.com) | Steam keys on other sites, shown as links only | No |

### 2. **Rules** - what each bot takes

A bot never claims what it already owns, and DLC only when it owns the base game. Playtests go to one bot at most, the
first by name that wants them. Adult-only content, and tags and games you ignore on the Steam store, are left out unless
you switch that off.

### 3. **Queue** - when it is claimed

Up to 25 claims per bot in 90 minutes, at least 10 seconds apart. When Steam says its limit is reached, the bot waits 91
minutes and loses nothing. When Steam doesn't answer, the offer is tried again up to five times.

### Good to know

- Games that were free to keep don't drop trading cards
- Free weekends aren't claimed: they are gone again afterwards
- Offers differ by country. **Store country** in **Rules** sets which store is read; Steam still decides by each account

## ⚙️ Configuration

Everything is on the page under **Rules**, and saved in `plugins/ASFFreebiesPlugin/data/settings.json`. To set it before the
first start, create that file; anything left out keeps its default:

```json
{
  "Rules": { "Enabled": false },
  "Sources": { "Country": "GB" }
}
```

| Setting | Default | Meaning |
|---------|---------|---------|
| `Rules.Enabled` | `true` | Claim automatically |
| `Rules.Games`, `Rules.Dlc` | `true` | Paid games and DLC that are free to keep |
| `Rules.AlwaysFree`, `Rules.Demos`, `Rules.Playtests` | `false` | Other free things |
| `Rules.SkipAdult`, `Rules.SkipStoreIgnored` | `true` | What to leave out |
| `Rules.MinReview` | `0` | Lowest percentage of positive reviews |
| `Rules.Limit` | `25` | Claims per bot in 90 minutes, 30 at most |
| `Rules.WaitWhilePlaying` | `true` | Wait while the account is in use |
| `Rules.WaitWhileFarming` | `false` | Wait while ASF farms cards |
| `Rules.Notify` | `true` | Message `SteamOwnerID` (in ASF's config) about claims |
| `Rules.Collect` | `false` | Add claimed games to a collection in the Steam library |
| `Rules.CollectionName` | `Freebies` | That collection's name; it is made if there is none |
| `Rules.AchievementsCollection` | empty | A second collection, for claimed games that have achievements |
| `Sources.Store`, `Feed`, `Community` | `true` | Where to look |
| `Sources.Keys` | `false` | Show GamerPower's key giveaways |
| `Sources.CheckMinutes` | `30` | Minutes between checks, 10 at least |
| `Sources.Country` | `GB` | Store country, two letters |

## 🐛 Troubleshooting

### Freebies isn't in the side menu

**Solutions:**
1. **Press Ctrl+F5** on ASF's web interface: the browser may show an older copy
2. **Look for `added a Freebies link to ASF-ui's menu`** in ASF's log
3. **Open `/Freebies/?standalone=1`** on ASF's address: the page works without the menu too

### The plugin doesn't load after an ASF update

**Problem:** ASF removes parts of .NET it doesn't use, so a plugin only runs in the ASF version it was built for.

**Solutions:**
1. **Install the zip for your ASF version**; its name ends in `-ASF-<ASF version>.zip`

### An offer stays in the queue

**Solutions:**
1. **Open Queue**: next to the bot's name it says what it is waiting for (offline, account in use, limit reached)

### Claiming failed

**Solutions:**
1. **Read the reason in History.** Not available in the account's country is the most common one
2. **Choose Claim anyway** to try once more

## 🔒 Security

- The page and its API are behind ASF's own IPC password. Set one if ASF's web interface can be reached from other devices
- The plugin only asks Steam for free licences; it has no code that buys anything
- Rules, history and the queue stay in the plugin's `data` folder. No account data is sent to the community list or GamerPower
- Collections are saved through a Steam service that Valve doesn't document. The plugin only adds games to the one you name, never
  to a dynamic one, and first keeps a copy of it in `data/collections`
- Steam publishes no rule about claiming free licences automatically. Use it at your own risk, as with ASF itself

To report a vulnerability privately, see the [Security Policy](SECURITY.md).

### Automated Checks

- CodeQL scans the code and GitHub Actions workflows on pushes, pull requests, and weekly.
- A daily check opens a pull request that moves `master` to ASF's newest stable release once the tests, build and trim check pass against it, or an issue if they don't, because ASF's plugin updater only installs a zip built for the exact ASF version running.
- Each push to `master` or `asf-v6` that changes the plugin with a new `<Version>` builds one release with a zip for each ASF version (both branches) and their SHA-256 checksums; a line of its own reading `[skip release]` in the commit message holds it (see [CONTRIBUTING.md](CONTRIBUTING.md#releases)).
- Dependabot keeps the GitHub Actions up to date weekly.

## 🛠️ Building

### Requirements

- **.NET SDK 11**, **git**, **python3** and **curl**, on Windows (Git Bash), Linux or WSL

### Build

```bash
git clone --recurse-submodules https://github.com/hemiipatu/ASF-Freebies.git
cd ASF-Freebies
dotnet test ASFFreebiesPlugin.Tests
tools/package.sh
```

This writes `dist/ASFFreebiesPlugin/`, ready to copy into ASF's `plugins` folder, and the release zip beside it. It also
checks the plugin against ASF's released build, which leaves out parts of .NET that a plugin could otherwise use by mistake.
The ASF submodule is pinned to the `7.0.1.10` tag; the `asf-v6` branch pins `6.3.11.7`.

### Screenshots

`docs/images/dark/` holds the same pictures in dark mode, for the website. `THEMES=dark` or `THEMES=light` in front of the command below takes only one set.

The screenshots in `docs/images/` use made-up bots, games and prices from a demo server.
The [Gallery](docs/GALLERY.md)'s own are in `docs/images/gallery/`. After a change to the page,
retake them with:

```bash
tools/screenshots/take.sh
```

## 📚 File Reference

| File | Purpose | Platform |
|------|---------|----------|
| `ASFFreebiesPlugin/` | The plugin and its page | All |
| `ASFFreebiesPlugin.Tests/` | Tests | All |
| `tools/package.sh` | Builds, checks and packages into `dist/` | Bash |
| `tools/retarget.py` | Moves the plugin to another ASF release | Python 3 |
| `tools/check-trim.sh`, `tools/TrimCheck/` | Checks the plugin against ASF's released build | Bash |
| `tools/screenshots/` | Demo server and screenshot script | Bash |
| `.github/workflows/ci.yml` | Tests, build, trim check and package | All |
| `.github/workflows/release.yml` | Builds and publishes a release with a zip for each ASF version | All |
| `.github/workflows/codeql.yml` | CodeQL security analysis | All |
| `.github/workflows/issue_triage.yml` | Labels new bug reports | All |
| `.github/workflows/source_health.yml` | Weekly check that every source answers; daily retarget to a new stable ASF release | All |
| `.github/dependabot.yml` | Weekly GitHub Actions updates | All |
| `docs/INSTALLATION_GUIDE.md` | Installation instructions | All |
| `docs/GALLERY.md` | Screenshots of every part of the project | All |
| `docs/site/` | Text for the project's [website](https://hemiipatu.github.io/) | All |
| `docs/design.md` | What the plugin relies on in ASF, ASF-ui and Steam | All |
| `CONTRIBUTING.md` | Commit message and release conventions | All |
| `SECURITY.md` | How to report a vulnerability privately | All |
| `THIRD-PARTY-NOTICES.md` | Third-party work and services | All |
| `LICENSE` | GPL v3 License | All |

## 📄 License

This project is licensed under the **GNU General Public License v3.0**. See the [LICENSE](LICENSE) file for details.
Parts from other projects, such as ASF-ui's styles, are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## 🤝 Contributing

To report issues or suggest improvements:

1. **Check existing issues:** [https://github.com/hemiipatu/ASF-Freebies/issues](https://github.com/hemiipatu/ASF-Freebies/issues)
2. **Submit a new issue:** [https://github.com/hemiipatu/ASF-Freebies/issues/new/choose](https://github.com/hemiipatu/ASF-Freebies/issues/new/choose)
3. **Provide details:**
   - Operating system and version
   - ASF and ASF-Freebies versions
   - Full error message or description of unexpected behaviour
   - Steps to reproduce the issue

See [CONTRIBUTING.md](CONTRIBUTING.md) for commit message conventions.

## 🔗 Related Resources

- [ArchiSteamFarm](https://github.com/JustArchiNET/ArchiSteamFarm)
- [ASF-SAM](https://github.com/hemiipatu/ASF-SAM), achievements for ASF bots, in the same style
- [ASFinfo](https://github.com/C4illin/ASFinfo), which finds the community list's entries
- [GamerPower](https://www.gamerpower.com)

---

**Last Updated:** January 2027
