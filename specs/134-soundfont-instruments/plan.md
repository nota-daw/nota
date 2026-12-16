# Implementation Plan: SoundFont Instruments

**Branch**: `134-soundfont-instruments` | **Date**: 2026-12-16 | **Spec**: [spec.md](spec.md) | **Issue**: [#1076](https://github.com/nota-daw/nota/issues/1076)

**Input**: Feature specification from `/specs/134-soundfont-instruments/spec.md`

## Summary

Every `.sf2` file in the user's SoundFont folders becomes its own instrument at the top level
of the instrument browser, next to Nota Volt and the other built-ins. Underneath, they share
**one new built-in instrument kind, `SoundFont = 21`**, written in-tree: an SF2 reader, a
shared read-only sample bank loaded in the background, and a 64-voice sample engine that
honours the file's zones, tuning, loops, exclusive classes and volume envelopes. The card
offers the shared envelope panel (A/D/S/R *adjusting* the file's envelopes, neutral = as
designed), Volume, Pan and Tune, plus a preset picker for multi-preset files.

The file path and preset travel in the instrument's **existing state blob**, so project
save/load, undo, duplication and automation reuse the generic built-in paths. The only new
C ABI call is `nota_engine_add_soundfont_track`. Folder management mirrors Preferences →
Plug-ins. Not built on Nota Mosaic. Decisions and their reasons: [research.md](research.md).

## Nota: Read Before Planning

Consult the matching source of truth before designing:

- **Engine work** → [`ARCHITECTURE.md`](../../ARCHITECTURE.md): the AR rules table is binding (AR-4 lock-free queue, AR-5 immutable snapshots, AR-6 audio-thread restrictions, AR-7 pure C ABI, AR-9 `Transport` is the only source of musical time), alongside the native modular & readability gates (`PUBLIC include/` vs `PRIVATE src/`, acyclic DAG, self-contained `< 180`-line public `Engine::*` headers passing `test_headers_compile`, split `> 400`-line devices / no `> 1,000`-line monoliths, Objective-C++ in `*_mac.mm`, zero leaked SDK headers or `juce::*` exports, RAII without raw `new`/`delete` in `modules/*` domain code, `NOTA_STRICT_WARNINGS_AS_ERRORS=ON` + `dev-asan` + clean `.clangd`, and mandatory `clang-format -i` before concluding engine edits).
- **UI work** → [`DESIGN.md`](../../DESIGN.md) (Studio design language) and the `nota-design` skill.
- **A built-in instrument / audio or MIDI effect** → the `nota-instrument` skill (DSP class, kind registration across C++ and C#, device-card UI).
- **Build / packaging** → [`BUILD.md`](../../BUILD.md).
- **Anything** → [`CONTRIBUTING.md`](../../CONTRIBUTING.md): licensing, dependency policy, PR expectations.

## Technical Context

**Language/Version**: C++20 (engine: reader, bank, voices, instrument, one C ABI call); C# / .NET 10 (header reader, folder library, settings, browser rows, insertion, card, preferences, tests).

**Primary Dependencies**: None new. Avalonia (existing UI), catch2 (existing native tests). No SF2 library — see research R4.

**Storage**: Project files store the instrument's state blob (params + absolute path + bank + program) via the existing generic path. App settings gain `SoundFontFolders`. A discovery cache `<data dir>/soundfont-index.json`. Default folder `<data dir>/SoundFonts`.

**Audio-Thread Impact** *(required)*: New built-in instrument rendering on the audio thread. Allocation-free after construction: voices pre-sized; sample data and region tables are built and loaded off the audio thread and published through an atomic pointer, retired after two render epochs (AR-5/AR-6). Params are `std::atomic<float>` plugin params (the existing automation route). No locks, I/O or logging in `render`, `noteOn`, `noteOff`. State changes (`setState`) run on the message thread and only publish.

**Testing**: catch2 (native reader + region resolution), `tests/Nota.UnitTests` (C# header reader, library index), `tests/Nota.SmokeTest` (end-to-end through the C ABI; FR-024), headless device-tabs check if the card is listed there. SF2 test files are generated in code, never committed as binaries (research R15).

**Target Platform**: Windows x64/ARM64, macOS, Linux (all existing Nota targets; nothing platform-specific).

**Project Type**: Desktop application (native engine + managed app).

**Performance Goals**: Discovery of 100 files / 5 GB < 5 s with a responsive UI (SC-002); 32 voices cost per voice no more than the existing sample-based built-ins (SC-005); loading a 500 MB file is bounded by disk read, with no dropouts elsewhere (SC-003).

**Constraints**: AR-6 on the audio thread; memory ≈ one copy of a file's samples however many tracks use it (SC-004) — samples kept as 16-bit (+ optional 24-bit low byte), not float; devices > 400 lines split into focused files; public headers free of third-party/OS headers.

**Scale/Scope**: SoundFonts up to ~1 GB, files with up to a few thousand presets (GM sets have 128–300), 64 voices per instrument; one new instrument kind, one device card, one Preferences block, browser rows.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Principle | Status | How |
|---|---|---|
| 0. Issue first | ✅ | [#1076](https://github.com/nota-daw/nota/issues/1076), claimed 2026-12-16 with this scope; PR/commits reference it. |
| I. Real-time audio safety | ✅ | Loading and table building off the audio thread; atomic publish + epoch retirement; pre-sized voices; atomic params (R7, R8). |
| II. Boundary discipline | ✅ | One new C ABI call in `nota_engine.h`; managed import only in `Nota.Engine/Interop`; new code in `modules/devices/src/` (private), no JUCE (R3). |
| III. Licensing hygiene | ✅ | No new dependency; every new file gets the two-line AGPL SPDX header (R4). |
| IV. Verification gate | ✅ | Smoke test extended for load/play/preset/automation/save/duplicate/missing/broken files (R15). |
| V. One logical change per PR | ✅ | One feature, one issue. Slices are ordered so each user story can land as its own PR if reviewers prefer (see Project Structure → delivery order). |
| VI. Docs in sync | ✅ | CHANGELOG `[Unreleased]`, FEATURES.md (`nota-features`), user docs (`nota-docs`; the sibling `../nota-docs` repo is not checked out on this machine — clone it before that task). |
| VII. Spec first | ✅ | spec → clarify (2 answers recorded) → this plan → tasks. |
| VIII. Rules never weakened | ✅ | No exceptions requested. |
| IX. Native readability & formatting | ✅ | Instrument split into reader / bank / regions / params / voice / device files, each < 400 lines; `clang-format -i` on every changed native file; strict warnings. |

No violations → Complexity Tracking is empty.

**Post-design re-check (after Phase 1)**: ✅ unchanged. The design added no ABI beyond R3, no dependency, and no audio-thread work beyond reading published tables.

## Project Structure

### Documentation (this feature)

```text
specs/134-soundfont-instruments/
├── spec.md
├── plan.md              # this file
├── research.md          # Phase 0 — decisions R1–R15
├── data-model.md        # Phase 1 — entities, state blob, params, telemetry, states
├── quickstart.md        # Phase 1 — how to validate end-to-end
├── contracts/
│   ├── c-abi.md         # the one new C ABI call + the generic calls relied on
│   ├── state-blob.md    # the instrument state layout (APPEND-ONLY params)
│   └── ui.md            # browser rows, card, preset picker, Preferences block
├── checklists/requirements.md
└── tasks.md             # Phase 2 (/speckit-tasks)
```

### Source Code (repository root)

```text
src/native/nota.engine/modules/
├── devices/
│   ├── include/nota/devices/DeviceIds.h          # + InstrumentKind::SoundFont = 21
│   ├── src/DeviceIds.cpp                         # + {21, "soundfont"}
│   ├── src/Registration.cpp                      # + regInst(SoundFont, …)
│   ├── CMakeLists.txt                            # + sources (NOTA_DEVICES_SOURCES)
│   └── src/instruments/soundfont/                # NEW — all < 400 lines each
│       ├── Sf2Reader.h / .cpp                    # RIFF sfbk parse + validation (R4)
│       ├── SoundFontBank.h / .cpp                # shared read-only samples + tables, weak cache, loader thread (R6, R7)
│       ├── SoundFontRegions.h / .cpp             # preset → flattened regions, generator resolution (R5)
│       ├── SoundFontParams.h / .cpp              # params enum, ids, names, value maps (R9)
│       ├── SoundFontVoice.h / .cpp               # read head, loops, DAHDSR, pan (R8)
│       └── SoundFontInstrument.h / .cpp          # Instrument: notes, render, state, telemetry, publish/retire
├── c_abi/include/nota/nota_engine.h              # + nota_engine_add_soundfont_track
├── c_abi/src/nota_engine_track.cpp               # + addInstrumentOrZero(e, "soundfont")
└── (tests) src/native/nota.engine/tests/devices/ # + test_devices_soundfont.cpp (generated SF2s)

src/managed/
├── Nota.Engine/
│   ├── TrackCollection.Editing.cs                # + InstrumentKind.SoundFont = 21 and its AddSoundFontTrack mapping
│   └── Interop/NativeMethods.*.cs                # + AddSoundFontTrack import
├── Nota.Application/
│   ├── Settings.cs                               # + SoundFontFolders
│   ├── Ports/ISoundFontLibrary.cs                # NEW — entries, rescan, find-by-name
│   ├── Instruments/SoundFont/Sf2Header.cs        # NEW — INFO + phdr reader (R4)
│   ├── Instruments/SoundFont/SoundFontState.cs   # NEW — state blob encode/decode (mirrors native)
│   ├── Instruments/SoundFontModel.cs             # NEW — Kind = 21, param ids/maps, telemetry indices
│   ├── Controllers/DevicePageCatalog.cs          # + "soundfont"
│   ├── Controllers/DevicePages.json              # + builtin:inst:soundfont
│   └── Localization/en.json                      # + strings
├── Nota.Infrastructure/
│   ├── SoundFonts/SoundFontLibrary.cs            # NEW — scan, index cache, default folder (R11)
│   └── Persistence/ProjectService.cs             # widen kind guard to 21; missing-file substitution (R12)
├── Nota.Presentation/
│   ├── ViewModels/BrowserViewModel.cs            # + SoundFontPath, sf: LibraryKey, RebuildSoundFontRows (R10)
│   └── DeviceInsertService.cs                    # widen guard; apply source after AddInstrument (R10)
├── Nota.App/
│   ├── PreferencesWindow.Plugins.cs (+ .SoundFonts.cs)  # SoundFont folders block (R11)
│   ├── DeviceCards/InstrumentCardFactory.cs      # + [21]
│   ├── DeviceCards/Instruments/SoundFontInstrumentCard.cs  # NEW — card (contracts/ui.md)
│   ├── DeviceCards/Rack/RackCard.Chains.cs, RackCardView.Drum.cs  # skip SoundFont rows (FR-008)
│   └── (composition root)                        # register SoundFontLibrary
└── Nota.Remote/RemoteParams.cs                   # + 21 => "SoundFont"

tests/
├── Nota.UnitTests/SoundFont/                     # Sf2Header, library index
└── Nota.SmokeTest/SoundFontTests.cs              # end-to-end (R15) + Program.cs wiring
```

**Structure Decision**: The instrument lives in its own folder under `modules/devices/src/instruments/soundfont/`, like every built-in, split by responsibility to stay under the 400-line device rule. Managed code follows the existing layering: pure parsing and models in `Nota.Application`, disk scanning in `Nota.Infrastructure`, browser and insertion in `Nota.Presentation`, card and Preferences in `Nota.App`.

### Delivery order (each step is testable on its own)

1. **Engine instrument** (US1 core): reader, bank, regions, voices, instrument, kind registration, add-track ABI; catch2 + a smoke test that loads a generated file and plays a note.
2. **Managed kind + insertion + persistence** (US1/US2): `InstrumentKind`, state blob mirror, insertion with a path, project save/load, duplicate.
3. **Card** (US2, US3): envelope panel, Volume/Pan/Tune, status line, preset picker, Locate…; controller pages; automation check.
4. **Folders + browser rows** (US1, US4): settings, library scan + cache, Preferences block, browser rows, palette, rack-menu exclusion.
5. **Missing files, broken files, docs**: substitution on load, locate flow, broken-file set, CHANGELOG / FEATURES / user docs.

## Complexity Tracking

> Fill ONLY if Constitution Check has violations that must be justified

No violations.
