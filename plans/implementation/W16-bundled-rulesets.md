# W16: the rulesets ship with Basil, trimmed to what the calculation loads

**First plan to carry out** (owner, 2026-12-01), before the spec audit fixes.

## Why

D39 and D40 (2026-11-24) took the osu! calculation stack out of the image: the program compiles against it
(`ExcludeAssets="runtime"`), and the operator's `ruleset update` downloads it from nuget.org into
`Data/Rulesets/<version>/`, checked against a manifest generated at build. A fresh server has no star rating, no pp and
refuses every import (D41) until the update runs, and the version can only ever be the one Basil was built against.

The owner (2026-12-01): the rulesets are fixed per Basil version, so the management mechanism buys nothing. Ship them
with Basil as ordinary runtime dependencies and keep only what the calculation needs, as issue #5 did on `main`
(commit `e617985c4`).

## Decision

Replaces D39, D40 and D41.

* The calculation stack is an ordinary runtime dependency of Basil: restored at build, published with the application,
  loaded by the default load context. One ruleset version per Basil version; a newer ruleset is a package update and a
  new Basil release.
* Only the assemblies the calculation path loads are shipped. Issue #5 measured them by running the calculation on all
  four modes inside a Linux container, and today's manifest measured the same set:

  | Group | Files |
  | --- | --- |
  | Rulesets | `osu.Game.Rulesets.Osu.dll`, `osu.Game.Rulesets.Taiko.dll`, `osu.Game.Rulesets.Catch.dll`, `osu.Game.Rulesets.Mania.dll` |
  | Core | `osu.Game.dll`, `osu.Framework.dll`, `osuTK.dll` |
  | Touched on the path | `ppy.ManagedBass.dll`, `Realm.dll`, `nunit.framework.dll`, `AutoMapper.dll`, `Newtonsoft.Json.dll`, `MessagePack.Annotations.dll` |

  Everything else the `ppy.*` packages bring (native libraries of BASS, SDL, FFmpeg, Veldrid, Realm; SignalR, Markdig,
  Humanizer, `osu.Game.Resources` and their satellite folders, and the rest) is left out of the publish output.
* Trimming works by **keeping a list**, not by deleting one: every file that comes only from the `ppy.*` package
  closure is removed except the thirteen above. Issue #5 deleted a list of Windows file names; that misses Linux natives
  (`.so`) and lets any new dependency of a later osu! version into the image unnoticed.
* No management: no `Data/Rulesets/`, no download, no manifest hashes, no `ruleset update`, no `Missing`/`Damaged`
  state. Stars and pp are available from the first start; imports never wait (D41 goes). A score that cannot be
  calculated still keeps `null` (D23 unchanged).
* The advisories that come through `osu.Game` and stay in the kept set (AutoMapper; F-068) are back in the image,
  suppressed with their written reason. SignalR and MessagePack (but `MessagePack.Annotations`) leave with the trim.

## Work

1. **Runtime references.** In `Basil.Infrastructure.Rulesets.csproj` and `Basil.Infrastructure.Beatmaps.csproj`, make
   the `ppy.*` references ordinary runtime references (drop `ExcludeAssets="runtime"`; keep `PrivateAssets` only if it
   still keeps the osu! packages out of other projects' compile graph). → verify: `dotnet build Basil.slnx -c Release`
   clean.
2. **The keep list.** One checked-in list of the thirteen file names (for example `Basil/osu-runtime.keep`, or an
   MSBuild item group in `Basil.csproj`). `tools/RulesetManifest` becomes the check of that list: it runs the
   calculation on the sample beatmaps of all four modes, records the assemblies loaded from the `ppy.*` closure, and
   fails when they differ from the list (`--check` in CI, as now). Its hash and package output goes.
3. **Trim at publish.** A target in `Basil/Basil.csproj` that removes, before the files are copied (filter
   `ResolvedFileToPublish` and the native runtime assets by their `NuGetPackageId`), every file whose package is
   reachable only through the `ppy.*` references, except the files on the keep list, plus the satellite resource
   folders that hold only those packages' resources. Packages Basil also uses for itself (if any overlap, for example
   `Newtonsoft.Json`) are not touched. → verify: the publish folder holds the thirteen and no other file from the
   osu! closure; list its size before and after.
4. **Remove the management.** `RulesetStore`, `RulesetManifest` (the type), the embedded `rulesets.manifest.json`,
   `RulesetUpdater`, `IRulesetUpdater`, `RulesetState`, `UpdateRulesets` and its handler, the events and replies that
   served only the update, `RulesetLibrary` members that served only it, `UpdateStatus`' ruleset part, the REST routes
   `GET /v1/settings/ruleset/version` and `POST /v1/settings/ruleset/update` (keep `GET /v1/version`, which names the
   ruleset version: now the package version), the CLI `ruleset update` and its state view (`RulesetCommands`), the
   start-up `Initialize` call (`HostApplication`), the stack checks in `BeatmapsetImporter` and `BeatmapsetScanner`
   (`rulesetsMissing`). Recalculating stars and pp (`POST /v1/beatmapsets/reload`, the pp recalculation) stays.
   → verify: `rg` finds no `Data/Rulesets`, `RulesetState`, `rulesets.manifest` or `ruleset update` left; the container
   check (`AddBasil()` with `ValidateOnBuild`, every registration resolved, against a deadline) is clean.
5. **Data layout.** `Data/Rulesets/` leaves the layout. Unreleased: no layout step, no migration.
6. **Sample beatmaps.** The check of step 2 needs the sample beatmaps of the four modes. They are in `tests/Assets/`,
   which is staged for deletion at the time of writing: keep them, or move them where the tool can read them.
7. **Documents.** `docs/for-technicians/configuration.md`, `docker.md`, `deployment.md` (no ruleset update, no
   `Data/Rulesets/`), `docs/for-developers/beatmap-ingestion.md` (imports never wait), `working-scopes.md`,
   `docs/for-agents/module-layout.md` and `persistence.md` where they describe the store, `plans/review/release-1.0.md`
   (D39 to D41 replaced by W16; F-111 and F-113 closed as moot; F-068 note), `CHANGELOG.md` (`Unreleased`).

## Done when

* Like issue #5's check: in the published Linux container, importing a beatmapset of each of the four modes and
  submitting a score loads exactly the thirteen assemblies from the osu! closure and no native module of it; stars and
  pp are present, with no command run and an empty `Data/`.
* `dotnet build Basil.slnx -c Release` clean; the container check clean; CI's keep-list check passes.
* The publish size before and after is recorded in the commit message.
* No test is run by the implementing agent (owner's rule); the coordinator smoke-runs the compose stack.

## Risks

* A later osu! version may load an assembly that is not on the list: the calculation then fails at run time. The CI
  check catches it when the package version changes, before release.
* A load failure of an osu! assembly is now a start-up or first-use error instead of a disabled feature; acceptable,
  because it means a broken build.

## Estimate

One Sonnet session: two project files, one publish target, the tool reduced to a check, the management removed from
about fifteen files, and the documents.
