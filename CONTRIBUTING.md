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
Keep the subject lowercase, under ~72 characters, without a trailing full stop.

## Pull requests

Open a pull request against `master` and fill in the template: summary, changed files, why, impact and testing.
Tick only the checks you actually ran.

## Before committing

```bash
dotnet test ASFFreebiesPlugin.Tests
tools/package.sh
```

`tools/package.sh` ends with "OK: every referenced type and member exists" when the plugin only uses parts of .NET and
SteamKit2 that ASF's trimmed release still has. A plugin that fails this check compiles but breaks inside ASF.

The version is in `Directory.Build.props`, `PAGE_VERSION` in `www/app.js` and every `?v=` in `www/index.html`; change them
together (the build checks them).

## Releases

Raise the version, merge, then run **Build and Create Release** by hand from the Actions tab. It tests, packages and
publishes `v<version>` with the zip and its checksum. ASF installs a plugin update only when the zip was built for the ASF
version it runs, so when ASF moves to a new stable release, check out its tag in `ArchiSteamFarm/`, update the version in the
docs, run the trim check and release again.
