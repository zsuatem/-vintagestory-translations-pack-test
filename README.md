# Polish Translations Pack for Vintage Story

Community-maintained Polish translations of Vintage Story mods, packed as one mod.

The translations are made in **Rusty Scriptorium**, the translation workshop of the team. Its Git synchronization pushes them into this
repository; this repository only adds the build tool and the `TranslationReloader` mod. Weblate is no longer used.

## Layout

```
README.md  projects.json  pack.json  glossary.json  CONTRIBUTORS.md
game/<slug>/…      the game (written by the workshop)
mods/<slug>/…      one directory per mod (written by the workshop)
tools/…            the build tool of the pack (this repository)
```

| Path | Written by | Content |
| --- | --- | --- |
| `pack.json` | workshop | The projects of the pack: `slug`, `name`, `kind`, `path` (the directory of the project, e.g. `mods/carryon`), `modId`, `version` (the working version), `directory` (its numbered directory under `path`), `forced` (the team took the project in also when it is translated in part) and `languages` (per language `total`, `translated`, `percent` and `included`: whether the project enters the pack in that language). Which projects are in the pack, and which of them go in also incomplete, is set in the workshop (*Administration → Git*, switches *In the pack* and *Also incomplete*), not here. |
| `mods/<slug>/<N>/assets/<domain>/lang/` | workshop | `en.json` of the mod version and the exported `pl.json`. |
| `mods/<slug>/<N>/contributors.json` | workshop | The people who translated that version (display names). |
| `projects.json`, `glossary.json`, `CONTRIBUTORS.md`, the rest of `game/` and `mods/` | workshop | The rest of the synchronization (see the workshop documentation, `docs/git.md`). |
| `tools/build/mods.cs` | this repository | The build tool. |
| `tools/build/modicon.png`, `tools/build/translators.txt` | this repository | The icon of the pack and extra names for the authors list. |
| `tools/TranslationReloader/` | this repository | The code mod that makes the translations of the pack win over the ones shipped by the mods. |
| `tools/dist/build-history.json`, `tools/dist/changelog_<version>.txt` | build tool | The released versions and their changelogs; committed, so every clone compares a new release with the last one. The zips are not committed. |

**Getting the pack:** players take the zip of the newest release (the releases of this repository or the mod page), not the files here.

The workshop never changes `tools/` or `README.md` (they are not its own paths; it writes `README.md` only when it is missing); it rewrites
`game/`, `mods/` and its root files on every synchronization.
**Never use *Replace the remote branch* in the workshop for this repository:** it makes a commit without history and drops every file
that is not the workshop's own (this README, the tool, the history of releases).

## Requirements

- .NET 10 SDK (the tool is a file-based app: `dotnet tools/build/mods.cs`; the game runs on .NET 10 since 1.22).
- `VINTAGE_STORY`: the directory of a game installation with `VintagestoryAPI.dll`, to build `TranslationReloader`.

```powershell
$env:VINTAGE_STORY = "C:\Program Files\Vintagestory"
```

## Building

```powershell
git pull                                   # the newest push of the workshop
# test build, not saved to the history
dotnet tools/build/mods.cs build 1.7.0-test.$(Get-Date -Format "yyyyMMddHHmmss") --no-history
# release
dotnet tools/build/mods.cs build 1.7.0
```

`build <version> [--no-history] [--language pl]` takes a SemVer version (`1.7.0`, a test build `1.7.0-test.<stamp>`; the game warns about any other form), reads `pack.json`, takes every project of the pack whose working version has a directory, and
packs every mod the workshop marks `included` for the language. By default only a **fully translated** mod is included; a **partly translated**
one goes in only when the team forced it (`forced: true`, *Also incomplete* in the workshop), with what is translated (at least one translated
text). The texts without a translation are absent from `pl.json`, so the game shows them in English (it falls back to `en` for a missing key) or
uses the mod's own translation; English is never written as a translation. The changelog (in the zip and in `tools/dist/`) and the console list the
forced partly translated mods with their share (`Olla v1.4.2: partly: 40.9% (9/22)`) and, shortly, the mods of the pack left out for missing
texts (`Olla v1.4.2 (40.9%)`; no share when nothing is translated). Without `languages` in `pack.json` (an older push) the tool applies the same
rule: a complete mod, or a forced one with anything translated. It writes `tools/dist/PolishTranslationsPack_v<version>.zip` with `modinfo.json` (authors: the names of `contributors.json` of the packed
directories, then `tools/build/translators.txt`), the `pl.json` files under `assets/<domain>/lang/`, `changelog.txt`, `modicon.png` and
`TranslationReloader.dll`. A release (without `--no-history`) is added to `tools/dist/build-history.json`, and the changelog compares it with the
previous release: added mods, mods with a new version and translation fixes (the same version, a changed hash of `pl.json`, also a partly
translated mod with more translated texts); the history keeps the translated share of every mod. Commit `tools/dist/build-history.json` and the
changelog after a release.

## How it works in the game

`TranslationReloader.dll` runs last (`ExecuteOrder() = double.MaxValue`), moves the origin of the pack to the end of the asset origins and
reloads the translations, so the files of the pack override the older translations shipped by the mods.

## Testing in the game

Copy the zip into `%APPDATA%\VintagestoryData\Mods` (or the `Mods` directory of a VS Launcher instance) next to the translated mods, start the
game with the Polish language and check a few strings of a packed mod; the log (`client-main.txt`) has `[Polish Translations Pack] ✓ Translations reloaded!`.
