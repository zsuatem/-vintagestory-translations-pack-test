# Rusty Scriptorium – exported files

This repository is written by Rusty Scriptorium, an unofficial community tool for translating Vintage Story and mods. The team works in the application; this is an additional copy and history of
the English sources, the translation files and the naming knowledge (docs/git.md of the application).

- `projects.json` – the projects (game and mods); `pack.json` – the projects of the translations pack with their working version,
  the numbered directory to pack and per language the translated share and whether it enters the pack.
- `<project>/versions.json`, `<project>/versions.txt` – which numbered directory holds the files of which versions (`1 → 1.20.2–1.21.4`).
- `<project>/<N>/assets/<domain>/lang/en.json` – the original English files of that state of the sources; `pl.json` (and other
  languages) next to them is the current translation exported for it.
- `<project>/rules/` – the decisions about families of names and the confirmed composition templates; `glossary.json` – the glossary.

Files under the project directories and the generated root files are rewritten by every synchronization. A change of a translation file
made here is imported into the application as a proposal (or as a current text flagged for review when the string had none) and then
the file is written again from the application. This file is written once and then left as it is.
