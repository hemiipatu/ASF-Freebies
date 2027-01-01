# Contributing

## Commit messages

This repo uses [Conventional Commits](https://www.conventionalcommits.org/):

```
<type>(<optional scope>): <short imperative summary>

<optional body: what changed and why>
```

Types:

| Type | Use for |
| --- | --- |
| `init` | the very first commit |
| `feat` | a new feature or user-visible capability |
| `fix` | a bug fix |
| `style` | look and layout (no behaviour change) |
| `perf` | speed or smoothness improvements |
| `refactor` | code changes that don't change behaviour |
| `docs` | README, guides, comments |
| `test` | adding or changing tests |
| `build` | build, packaging and tooling |
| `ci` | GitHub workflows and repository automation (`.github/workflows/`, `dependabot.yml`) |
| `chore` | everything else (version bumps, housekeeping) |

Scopes: `ui` (the page), `menu` (ASF-ui integration), `sources`, `claims`, `rules`, `commands`, `api`, `updates`.
Keep the subject lowercase, under ~72 characters, without a trailing full stop; put the plugin version in brackets when the
change ships in a new package, e.g. `fix(rules): ... (7.1.0.6)`.
Write in British English (behaviour, colour, licence) and dates as 1 December 2026.

## Pull requests

Open a pull request against `master` (or `asf-v6` for an ASF 6 backport, see [Branches](#branches)) and fill in the
template: summary, changed files, why, impact and testing. Tick only the checks you actually ran.

Pull requests are squash-merged, so the title becomes the commit message and the line in the release notes: write it as
a Conventional Commit too. Keep a bug fix in its own `fix:` pull request, so the notes list it under Fixes.

## Before committing

```bash
dotnet test ASFFreebiesPlugin.Tests
tools/package.sh
```

`tools/package.sh` ends with "OK: every referenced type and member exists" when the plugin only uses parts of .NET and
SteamKit2 that ASF's trimmed release still has. A plugin that fails this check compiles but breaks inside ASF.

The version is in `Directory.Build.props`, `PAGE_VERSION` in `www/app.js` and every `?v=` in `www/index.html`; change them
together (the build checks them).

The end of `www/asf-ui-menu.js` (side menu and plugin pages) is the same in ASF-SAM; change both together. See the
[design notes](docs/design.md).

## Build output

Everything a build or package step makes goes in `dist/` at the repository root, which Git ignores:

| Path | Contents |
| --- | --- |
| `dist/ASFFreebiesPlugin/` | the plugin folder, ready to copy into ASF's `plugins/` |
| `dist/ASFFreebiesPlugin-<version>-ASF-<ASF version>.zip` | the zip a release carries |

## Branches

| Branch | Builds for | Zip versions | Use |
| :--- | :--- | :--- | :--- |
| `master` | The current ASF major version (ASF 7) | 7.x.x.x | All new work |
| `asf-v6` | ASF 6.3.11.7 | 6.x.x.x | Fixes ASF 6 users need, nothing else |

Make every change on `master` first. If ASF 6 users need it too, cherry-pick the squash commit onto a branch from
`asf-v6` and open a pull request against `asf-v6`. Each branch keeps its own ASF submodule, target framework and
version series, so never merge one branch into the other.

## Version numbers

| Number | Example: 7.1.0.6 | Meaning |
| :--- | :--- | :--- |
| First | 7 | The ASF major version the zip is for: 7 for ASF 7, 6 for ASF 6 |
| Second | 1 | The version of the Freebies plugin itself: this is the first |
| Third | 0 | Goes up for major changes or releases of the plugin |
| Fourth | 6 | Goes up for minor changes |

Each branch's version goes up on its own, only when that branch changes, so the two don't have to match. 7.1.0.6 and
6.1.0.6 were given the same last three numbers because their features are identical.

## Releases

`.github/workflows/release.yml` (the same file on both branches) makes one release from both branches when the plugin
changes on either of them:

- **Release number:** `v0.8.0.<n>`, one more on every release.
- **Zips:** one per branch, `ASFFreebiesPlugin-<version>-ASF-<ASF version>.zip`, where `<version>` is that branch's
  `<Version>`. Bump it, with `PAGE_VERSION` and the `?v=` asset versions, only on the branch that changed; the other
  branch's zip is rebuilt with its version unchanged, so installed copies of it don't update. Nothing is released while
  both zips are already in a release.
- **Notes:** one section per ASF line, from these commit types since that line's previous release (the
  `asf7-<version>` and `asf6-<version>` tags the workflow adds).
- **Holding a release:** put `[skip release]` on a line of its own in the merge commit's message (for example in the
  squash body) to wait until the other branch's change is merged too; that merge then releases both. A message that
  only mentions it within a sentence doesn't hold anything. If a release was held by mistake, run the workflow by hand.
- **Merging during a release:** if either branch moves on while a release is building, that run publishes nothing and
  starts again from the newest commits, because GitHub can refuse to release older ones. If a newer commit is held, it
  stops instead.
- **Trying it:** run the workflow by hand with **dry run** ticked (and the branches to build) to get both zips and the
  notes as a workflow artifact without publishing.

ASF installs a plugin update only when the zip was built for the ASF version it runs, so when ASF moves to a new stable
release, a daily check opens a pull request that targets it. Before merging, load the built plugin in ASF and retake the
screenshots. To do it by hand, run `python3 tools/retarget.py <ASF version>`, the tests and `tools/package.sh`.
