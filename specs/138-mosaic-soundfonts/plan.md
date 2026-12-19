# Implementation Plan: SoundFonts in Nota Mosaic

**Branch**: `134-soundfont-instruments` (PR #1307) | **Date**: 2026-12-17 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/138-mosaic-soundfonts/spec.md`

## Summary

SF2 files play in **Nota Mosaic** instead of a standalone instrument. A managed
`Sf2Importer` turns a chosen SF2 preset into a Mosaic program (zones, one envelope,
an import report), exactly as `SfzImporter` does for SFZ. Mosaic's program grammar gains
`file <path> sf2=<index>` so its background loader reads samples straight out of the
`.sf2`, shared process-wide. Mosaic keeps playing the old program while a new one loads
and lets orphaned voices ring out, so a preset change doesn't cut notes. The SoundFont
folders, scan, browser rows (top level) and relink from PR #1307 stay; the rows now insert
Mosaic, and `.sfz` files are listed too. Kind 21 and everything only it used are removed.
Details and alternatives: [research.md](research.md).

## Nota: Read Before Planning

- **Engine work** → [`ARCHITECTURE.md`](../../ARCHITECTURE.md): AR-4/5/6 (loader threads
  and publication stay as they are; the audio thread gains one atomic store), native gates
  (new `Sf2Samples` files under 400 lines, `clang-format -i`, strict warnings).
- **UI work** → [`DESIGN.md`](../../DESIGN.md), `nota-design`: the preset picker sits in the
  Mosaic card's header strip like the SFZ articulation picker.
- **A built-in instrument** → `nota-instrument`: used in reverse — unregistering kind 21
  across C++ and C#.
- **Anything** → [`CONTRIBUTING.md`](../../CONTRIBUTING.md).

## Technical Context

**Language/Version**: C++20 (Mosaic loader, SF2 sample reading), C# / .NET 10 (importer,
browser, card, persistence, MCP).

**Primary Dependencies**: None new. Avalonia (card). The SF2 reader is in-tree (FR-013).

**Storage**: Project and preset files keep the Mosaic program text (now with
`sf2=` file keys and `source sf2 <path> <bank>:<program>`). SoundFonts in the browser
use the Browser's sample folders (no separate SoundFont folder list; the library's Folders
returns Settings.ResolvedSampleFolders()).

**Audio-Thread Impact**: Mosaic's render loop changes on a program switch: voices whose
sample left the program keep playing instead of being stopped, and render stores the count
of such voices in an atomic. No allocation, lock or I/O is added (AR-6). Samples are read
on Mosaic's existing loader threads; programs are published and retired on the message
thread as today (AR-5).

**Testing**: Catch2 engine tests (`tests/devices`: SF2 sample reading, `sf2=` refs, the
cache sharing, preset switch keeps notes); xUnit `Nota.UnitTests` (`Sf2Importer` mapping,
report, envelope choice, relink rewrite); `Nota.SmokeTest` (`--soundfont` reworked:
browser row → Mosaic plays, preset switch, save/reload, rack chain, relink); the
architecture check's inventory.

**Target Platform**: Windows, macOS, Linux desktop.

**Project Type**: Desktop app (native engine + managed UI).

**Performance Goals**: SC-002 — a ≈30 MB GM bank playable within 3 s of insertion;
import of the preset data under 200 ms on the UI's background task.

**Constraints**: AR-6 on the audio thread; files under 400 lines
(`MosaicInstrumentCard.cs` is already 1,450 lines, so the picker lives in its own file
and the card only places it).

**Scale/Scope**: Banks up to a few hundred MB and 128+ presets; a preset up to a few
hundred zones (Mosaic's existing limits apply).

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Principle | Status | Note |
|---|---|---|
| 0 Issue first | ✅ | #1076; PR #1307 continues. |
| I Real-time safety | ✅ | One atomic store added on the audio thread; reading, freeing and publishing stay off it (R3). |
| II Boundary discipline | ✅ | No new C ABI; one function removed (`nota_engine_add_soundfont_track`). Program text crosses as today. |
| III Licensing | ✅ | No dependency; new files carry SPDX headers. |
| IV Verification | ✅ | Smoke `--soundfont` reworked to drive Mosaic end to end; engine change covered by Catch2 and smoke. |
| V One logical change | ✅ | Still "SoundFont support (#1076)", now through Mosaic; the removal is part of it. |
| VI Docs in sync | ✅ | CHANGELOG / FEATURES entries rewritten (Mosaic bullet gains SF2; standalone bullet removed). User manual deferred, as before. |
| VII Spec first | ✅ | This spec. |
| VIII Rules not bent | ✅ | — |
| IX Native gates | ✅ | `Sf2Samples` < 400 lines, registries untouched, `clang-format`. |

**Re-check after Phase 1 design**: still passes. The contracts add no C ABI and no
dependency; the only audio-thread change is R3's atomic orphan count; the program-text
additions are optional keys, so older text still parses.

## Project Structure

### Documentation (this feature)

```text
specs/138-mosaic-soundfonts/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── program-text.md   # the sf2= file key and source record
│   ├── ui.md             # browser rows, preset picker, banners
│   └── mcp.md            # import_sf2 / preset choice
└── tasks.md              # /speckit-tasks
```

### Source Code (repository root)

```text
src/native/nota.engine/modules/devices/
├── src/instruments/mosaic/
│   ├── MosaicProgram.{h,cpp}   # file … sf2= key; loader reads SF2 samples; cache key path#index
│   ├── Sf2Samples.{h,cpp}      # NEW: SF2 chunk walk + shdr + read one sample (from Sf2Reader)
│   └── Mosaic.{h,cpp}          # live() = last ready; orphan voices ring out; reap waits
├── src/instruments/soundfont/  # REMOVED (kind 21)
├── src/Registration.cpp, src/DeviceIds.cpp, include/nota/devices/DeviceIds.h   # kind 21 out
└── CMakeLists.txt
src/native/nota.engine/modules/c_abi/   # nota_engine_add_soundfont_track removed
src/native/nota.engine/tests/devices/   # soundfont tests → mosaic SF2 tests; Sf2TestFiles.h kept

src/managed/
├── Nota.Application/Instruments/Mosaic/
│   ├── Sf2Importer.cs          # NEW: preset → MosaicProgram + SfzImportReport-style report
│   ├── Sf2Zones.cs             # NEW: generator merge (port of SoundFontRegions.cpp)
│   └── MosaicProgram.cs        # Files carry an optional SF2 sample index
├── Nota.Application/Instruments/SoundFont/   # Sf2Header, SoundFontState removed; SoundFontFolders removed
├── Nota.Application/Instruments/SoundFontModel.cs, Displays/…SoundFont.cs, DevicePages.json entry,
│   RackChainRules, Nota.Remote RemoteParams   # kind 21 entries removed
├── Nota.Infrastructure/SoundFonts/          # library scans .sfz too; relink rewrites program refs
├── Nota.Infrastructure/Persistence/         # load-time relink for Mosaic sf2 programs
├── Nota.Presentation/DeviceInsertService.cs # SoundFont row → Mosaic + import
├── Nota.Presentation/ViewModels/BrowserViewModel.cs  # rows for .sf2 and .sfz
├── Nota.App/DeviceCards/Instruments/MosaicInstrumentCard.cs  # places the preset picker; SF2 source tag
├── Nota.App/DeviceCards/Mosaic/Sf2PresetPicker.cs  # moved from SoundFontPresetPicker
├── Nota.App/DeviceCards/Instruments/SoundFontInstrumentCard.cs  # REMOVED
├── Nota.App/PreferencesWindow.SoundFonts.cs  # kept
└── Nota.Mcp/Tools/MosaicTools.cs  # import_sf2 (path, preset)

tests/
├── Nota.UnitTests/SoundFont/  # importer tests added; state tests removed
├── Nota.SmokeTest/SoundFont*.cs  # reworked around Mosaic
└── Nota.ArchitectureTests/Inventory/devices.tsv  # card row retired, picker row moved
```

**Structure Decision**: Mosaic owns SF2 playback; the browser sample-folder code is the folder
list SoundFonts are discovered from.

## Complexity Tracking

No violations.
