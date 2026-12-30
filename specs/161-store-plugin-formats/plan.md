# Implementation Plan: CLAP, LV2 and VST2 plug-ins in Downloads

**Branch**: `feat/161-store-plugin-formats` | **Date**: 2026-12-30 | **Spec**: [spec.md](spec.md)

## Summary

The registry publishes a second list, `index-2.json` (schema 2), with all formats; `index.json`
(schema 1) stays VST3-only for Nota 0.64 and older. The store reads the second one, gives every
plug-in a format, and files it under `<data>/plugins/<format>/<id>`. The scan paths for those
folders already exist (`PluginStoreScanPaths`). The pane gets the agreed filter row.

## Technical context

- **Touches**: `Nota.Application` (store port), `Nota.Infrastructure/PluginStore`, `Nota.App`
  (Downloads, missing plug-ins, rescan), `Nota.Mcp` (store tools), one function in `pluginscanner`.
- **Audio-thread impact**: none. **New dependencies**: none. **C ABI**: unchanged.
- **Storage**: `installed.json` entries gain `format`; an entry without it is VST3.

## Decisions

1. **Format per plug-in.** `StorePlugin.Format` comes from `provides`. An entry with only unknown
   formats is skipped. `ProvidesIds` holds CLAP ids and LV2 URIs.
2. **One matching rule.** `StorePlugin.Supplies(format, key)` is used by the missing plug-in offer
   and by the assistant's catalog ids: same format, then identifier for CLAP and LV2, name for
   VST2 and VST3.
3. **Folders.** Install, update and removal use the installed copy's format. When a plug-in
   changes format, the new copy is staged first. Then the old folder is moved aside (Windows
   refuses that while the plug-in is loaded, and nothing has changed then), and moved back if the
   swap fails. It is deleted once the new copy is in place and recorded. The folder it was
   moved to goes last and names the new format, so a swap cut short anywhere is finished or undone
   at the next start, change of format or removal.
4. **Bundle suffix is checked** before anything is copied: `.vst3`, `.clap`, `.lv2`, and
   `.vst` / `.dll` / `.so` for VST2.
5. **Rescan by format.** Only the folders of the affected formats are scanned, one after another.
6. **Engine: a scan can be limited to one format** (`nota_pluginhost_scan_format`). A
   single-folder scan asks every file-based backend, so a library inside an LV2 bundle (or a Linux
   VST3 bundle) is probed as VST2 and remembered as failed. A store rescan names the format
   instead. The user's scan paths don't decide it: they may lack the store folder.

*Rejected*: falling back to `index.json` when `index-2.json` is missing. It would hide a registry
publishing fault, and the list is published before this ships.

## Verification

- `--store`: list, install, update and remove per format; old install records; matching; a wrong
  suffix; a format change, also one that fails half-way. Store tools test: format field and catalog ids.
- Engine test: which backends a scan for one format asks.
- The pane against the mockup in a dark and a light theme; the full Windows build script.

## Constitution check

Issue [#1588](https://github.com/nota-daw/nota/issues/1588) and an agreed mockup exist. AGPL
headers on new files, audio thread and C ABI untouched, `clang-format` on the engine files, docs in
the same change. No violations.
