---

description: "Task list for SoundFont Instruments (issue #1076)"
---

# Tasks: SoundFont Instruments

**Input**: Design documents from `/specs/134-soundfont-instruments/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md)

**Tests**: Included — the spec requires smoke-test coverage (FR-024) and the constitution requires new C ABI surface to be smoke-tested. SF2 files used by tests are **generated in code**, never committed as binaries (research R15).

**Organization**: Tasks are grouped by user story so each can be implemented and tested on its own.

**Issue**: every commit references `Refs #1076`.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies on incomplete tasks)
- **[Story]**: US1 play a SoundFont · US2 shape the sound on the card · US3 pick a preset · US4 manage folders

## Path Conventions

- Engine: `src/native/nota.engine/modules/…` — new instrument in `modules/devices/src/instruments/soundfont/`
- Managed: `src/managed/<Project>/…`
- Tests: `src/native/nota.engine/tests/devices/` (catch2), `tests/Nota.UnitTests/`, `tests/Nota.SmokeTest/`
- Every new source file starts with the two-line AGPL SPDX header used across the repo.
- Every native file touched: `clang-format -i` (root `.clang-format`) before the task is done; each new device file stays < 400 lines.

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Register the new kind and create the empty module so everything after compiles.

- [X] T001 Add `SoundFont = 21` to `InstrumentKind` in `src/native/nota.engine/modules/devices/include/nota/devices/DeviceIds.h` (after `Custom = 20`, comment `// SoundFont player (specs/134)`) and `{21, "soundfont"}` to the slug table in `src/native/nota.engine/modules/devices/src/DeviceIds.cpp`
- [X] T002 Create `src/native/nota.engine/modules/devices/src/instruments/soundfont/` with header/source pairs `Sf2Reader`, `SoundFontBank`, `SoundFontRegions`, `SoundFontParams`, `SoundFontVoice`, `SoundFontInstrument` (declarations only, each with its SPDX header and a comment header explaining why the file exists), and add the six `.cpp` files to `NOTA_DEVICES_SOURCES` in `src/native/nota.engine/modules/devices/CMakeLists.txt`
- [X] T003 [P] Add `SoundFont = 21` to the managed `InstrumentKind` enum in `src/managed/Nota.Engine/TrackCollection.Editing.cs`
- [X] T004 [P] Create a shared C# SF2 **test-file writer** `tests/Nota.SmokeTest/SoundFont/Sf2TestFiles.cs` (linked into `tests/Nota.UnitTests` via the csproj) that writes valid RIFF `sfbk` files: `INFO` (`ifil` 2.01, `INAM`), `sdta/smpl` with a 1 kHz-at-root sine cycle sample (44.1 kHz, 16-bit, looped), and `pdta` with a configurable list of presets; variants: single preset; 3 presets (bank 0 prog 0/1, bank 128 prog 0); two velocity layers; a stereo pair (left/right samples, pan −500/+500); an exclusive class; loop modes 0/1/3; plus broken variants: wrong magic, truncated mid-`smpl`, `phdr` size not a multiple of 38, out-of-range bag index, SF3 (`ifil` major 3)
- [X] T005 [P] Port the same writer to C++ as a test helper `src/native/nota.engine/tests/devices/Sf2TestFiles.h` (header-only, test target only) and register a new catch2 target `catch2_test_devices_soundfont` with `test_devices_soundfont.cpp` in `src/native/nota.engine/tests/devices/CMakeLists.txt`

**Checkpoint**: the solution builds with an empty kind 21 module.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: The engine instrument and its managed mirror. Every story needs a kind-21 instrument that loads a file named in its state and plays it.

**⚠️ CRITICAL**: No user story work can begin until this phase is complete.

### Tests for the foundation (write first, see them fail)

- [ ] T006 [P] catch2 reader tests in `src/native/nota.engine/tests/devices/test_devices_soundfont.cpp`: each valid generated file parses with the expected preset/instrument/zone/sample counts; each broken variant returns the matching unplayable reason (`1 not SF2 · 2 truncated · 3 SF3 unsupported · 4 inconsistent records`) without throwing or reading out of bounds (run under `dev-asan`)
- [ ] T007 [P] catch2 region tests in the same file: generator resolution "instrument value (else instrument global, else default) **plus** preset offset (else preset global, else 0); ranges intersect"; root key from `overridingRootKey` else `shdr.originalPitch`; `tuneCents = coarseTune×100 + fineTune + pitchCorrection`; `attenDb = initialAttenuation × 0.4 / 10`; `pan = pan/500`; loop points include address offsets (coarse ×32768); non-intersecting zones dropped; `byKey` lookup returns only covering regions
- [X] T008 [P] catch2 instrument tests in the same file: state round-trip (`getState`→`setState`→`getState` identical); `setState` tolerance (shorter N keeps defaults, longer N ignored, no magic → params only); a note at the root key renders a sine at the expected frequency (zero-crossing count) after the bank is Ready; silence before Ready; `clone()` shares the bank (same pointer) and copies params/source

### Implementation

- [X] T009 Implement `Sf2Reader` in `src/native/nota.engine/modules/devices/src/instruments/soundfont/Sf2Reader.h/.cpp`: parse RIFF `sfbk` → `INFO` (`ifil`, `INAM`), `sdta` (`smpl`, optional `sm24`), `pdta` (`phdr`, `pbag`, `pmod`, `pgen`, `inst`, `ibag`, `imod`, `igen`, `shdr`); validate per research R4 ("chunk sizes within the file; record counts consistent with terminal EOP/EOI/EOS records; bag/gen indices monotonic and in range; sample start/end/loop within `smpl`"); detect SF3 (`ifil` major 3 or `shdr` sample type bit 0x10); return a result with an unplayable reason code; header-only mode that skips `sdta` by seeking. Plain `std::` I/O, no third-party code
- [X] T010 Implement `SoundFontBank` in `…/soundfont/SoundFontBank.h/.cpp`: immutable after load; `samples16` (`std::vector<int16_t>`), `samples8` (`sm24`, may be empty), the validated `pdta` tables, `info`; atomic state Loading · Ready · Unplayable(reason) and progress (bytes read / file size); a process-wide weak cache keyed by canonical absolute path (FR-013) guarded by a mutex used **only** off the audio thread; `acquire(path)` returns the cached bank or starts a loader `std::thread` (detached via a shared_ptr keep-alive, like the existing async loaders)
- [X] T011 Implement `SoundFontRegions` in `…/soundfont/SoundFontRegions.h/.cpp`: build a `RegionTable` for (bank, program) per data-model.md § Region / RegionTable — fields `keyLo, keyHi, velLo, velHi, sample, start, end, loopStart, loopEnd, loopMode (0 none · 1 continuous · 3 until release), rootKey, tuneCents, scaleTuning, attenDb, pan (−1..+1), exclusiveClass (0 = none), env {delay, attack, hold, decay, sustain dB, release, keyToHold, keyToDecay}, sampleRate`; `byKey[128]` index ranges; `presetFound` false → first preset (lowest bank, then lowest program); `representativeEnv` from the first region covering key 60 at velocity 100; ignored generators/modulators counted for one debug log line (not on the audio thread)
- [X] T012 [P] Implement `SoundFontParams` in `…/soundfont/SoundFontParams.h/.cpp`: the APPEND-ONLY param enum and table from [contracts/state-blob.md](contracts/state-blob.md) — `volume 0.7071`, `pan 0.5`, `transpose 0.5`, `fine 0.5`, `attack 0.5`, `decay 0.5`, `sustain 0.5`, `release 0.5` — ids, names, defaults and value maps (time scale `2^((v − 0.5) × 8)`; sustain below 0.5 scales the zone level by `v/0.5`, above lerps toward 0 dB; transpose `round((v − 0.5) × 48)` st; fine `(v − 0.5) × 200` cents; volume gain² curve to +6 dB; equal-power pan)
- [X] T013 Implement `SoundFontVoice` in `…/soundfont/SoundFontVoice.h/.cpp`: 4-point Hermite read head over int16(+int8) samples converted to float on read; pitch ratio `2^((key − root)×scaleTuning/100 + tune + transpose + fine + bend)/12) × sampleRate/projectRate` (FR-011); loop modes 0/1/3 (mode 3 leaves the loop on release); DAHDSR in SF2 units with the A/D/R time scales and sustain map applied at note-on; equal-power pan combined with the region pan; ~5 ms kill fade for steals and exclusive-class cuts; no allocation
- [X] T014 Implement `SoundFontInstrument` in `…/soundfont/SoundFontInstrument.h/.cpp` (`final : public Instrument`, `kind() = 21`, `displayName()` = file name or "SoundFont"): 64 voices + fade pool pre-sized in the constructor; `noteOn` scans `byKey[pitch]` for regions matching velocity and starts one voice per region (stereo pairs start together, FR-010), applies exclusive classes; `noteOff`, sustain pedal CC64 (`handlesSustain()`), pitch bend ±2 st; steal quietest released → quietest → oldest; `render` reads the live `RegionTable*` atomically and is allocation/lock/I/O-free (AR-6); `hasTail/isIdle/wake/needsIdleRender` sleep contract (FR-016)
- [X] T015 Implement state and publication in `SoundFontInstrument.cpp`: `getState/setState` exactly per [contracts/state-blob.md](contracts/state-blob.md) (`"NSF1"`, version 1, N floats, `uint32` path length + UTF-8 path, `int32` bank, `int32` program; −1/−1 = first preset; tolerant decoding); `setState` on the message thread acquires the bank and, once Ready, builds and publishes the table through an atomic pointer; the replaced table is retired and freed after two render epochs (render increments the epoch); a preset change on the same path publishes a new table without reloading and without cutting sounding voices (voices hold the table they started with until retired); `clone()` copies params + source and shares the bank
- [X] T016 Implement telemetry in `SoundFontInstrument::scopeRead` per data-model.md § Telemetry (APPEND-ONLY indices: `0 status 0 empty · 1 loading · 2 ready · 3 missing · 4 unplayable`, `1 progress`, `2 voices`, `3 preset found`, `4/5 bank/program`, `6 peak`, `7 reason`, `8–15 representative envelope after adjustment`, `16… loudest voice env stage/progress`); status transitions per the data-model state machine (absent file → Missing; failed parse → Unplayable; params and source kept in every state)
- [X] T017 Register the factory `regInst(InstrumentKind::SoundFont, [] { return std::make_shared<SoundFontInstrument>(); });` in `src/native/nota.engine/modules/devices/src/Registration.cpp`
- [X] T018 Add `NOTA_API int32_t nota_engine_add_soundfont_track(NotaEngine* engine);` with its doc comment from [contracts/c-abi.md](contracts/c-abi.md) next to `nota_engine_add_twin_track` in `src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h`, implemented as `return addInstrumentOrZero(e, "soundfont");` in `src/native/nota.engine/modules/c_abi/src/nota_engine_track.cpp`
- [X] T019 Add the managed import `AddSoundFontTrack` in `src/managed/Nota.Engine/Interop/NativeMethods.Tracks.cs` and `InstrumentKind.SoundFont => NativeMethods.AddSoundFontTrack(handle)` in the `AddInstrument` switch in `src/managed/Nota.Engine/TrackCollection.Editing.cs`
- [X] T020 [P] Create `src/managed/Nota.Application/Instruments/SoundFont/SoundFontState.cs`: encode/decode the blob identically to the native layout (round-trip test in T024), with `Path`, `Bank`, `Program`, `float[] Params`
- [X] T021 [P] Create `src/managed/Nota.Application/Instruments/SoundFontModel.cs`: `Kind = 21`, param ids and indices mirroring T012, display maps (dB, L/C/R, st, cents, "×1.0"/"as file"), telemetry index constants mirroring T016, status enum
- [X] T022 [P] Create `src/managed/Nota.Application/Instruments/SoundFont/Sf2Header.cs`: read `INFO` (`ifil`, `INAM`) and `pdta/phdr` only, seeking past `sdta` by chunk size; validate per data-model.md ("RIFF + `sfbk` magic; chunk sizes within the file; `phdr` size a multiple of 38 and ≥ 2 records (last = "EOP"); `ifil` major 2 (3 → Unsupported)"); return status Playable · Unsupported · Invalid and presets sorted by bank then program (`Name` trimmed at NUL, Latin-1)
- [ ] T023 Run `clang-format -i` on every native file from T001–T018 and build with `NOTA_STRICT_WARNINGS_AS_ERRORS=ON`; T006–T008 pass
- [X] T024 [P] Unit tests in `tests/Nota.UnitTests/SoundFont/Sf2HeaderTests.cs` and `SoundFontStateTests.cs`: header reader against every T004 variant (status and preset lists), blob round-trip and tolerance

**Checkpoint**: a kind-21 track created through the C ABI plays a file named in its state; the managed side can encode that state and list a file's presets.

---

## Phase 3: User Story 1 — Play a SoundFont as an instrument (Priority: P1) 🎯 MVP

**Goal**: Each `.sf2` in the default SoundFont folder appears as its own top-level instrument; inserting it plays the file's first preset.

**Independent Test**: Put a single-preset SF2 in the default folder, start Nota, insert it from the browser, play a note → audio at the expected pitch (quickstart §2).

### Tests for User Story 1

- [ ] T025 [P] [US1] Smoke tests in `tests/Nota.SmokeTest/SoundFontTests.cs` (wired from `tests/Nota.SmokeTest/Program.cs` next to `MosaicTests.Run()`): add a SoundFont track via `AddInstrument(InstrumentKind.SoundFont)`, set a generated file's state, wait for status 2, play the root key and check pitch and non-silence; silence before Ready; 48 kHz project with a 44.1 kHz file stays in tune; stereo pair renders different L/R; exclusive class cuts the earlier note; every broken variant ends Unplayable with no crash and no render overrun (SC-007); ten tracks of one file report one bank in memory (SC-004, via telemetry/RAM estimate)
- [X] T026 [P] [US1] Unit tests in `tests/Nota.UnitTests/SoundFont/SoundFontLibraryTests.cs`: scanning a temp folder tree finds `.sf2` in subfolders, skips Invalid/Unsupported files, reuses the index for unchanged files (size + modified time), drops deleted files on rescan

### Implementation for User Story 1

- [X] T027 [P] [US1] Add `public List<string> SoundFontFolders { get; set; } = new();` to `src/managed/Nota.Application/Settings.cs`, with the default `<data dir>/SoundFonts` folder created on first run and inserted when the list is empty
- [X] T028 [P] [US1] Create the port `src/managed/Nota.Application/Ports/ISoundFontLibrary.cs`: `IReadOnlyList<SoundFontEntry> Entries`, `event Changed`, `Task ScanAsync()`, `SoundFontEntry? FindByName(string fileName, long? size)`; and the records `SoundFontEntry` (`Path, DisplayName, Folder, Size, Modified, BankName, Presets, Status`) and `SoundFontPresetInfo` (`Bank 0–16383, Program 0–127, Name`) in `src/managed/Nota.Application/Instruments/SoundFont/SoundFontEntry.cs`
- [X] T029 [US1] Implement `src/managed/Nota.Infrastructure/SoundFonts/SoundFontLibrary.cs`: background recursive scan of `Settings.SoundFontFolders` with `Sf2Header`; index cache `<data dir>/soundfont-index.json` (`{ "version": 1, "files": [ { "path", "size", "modified", "status", "bankName", "presets": [ { "bank", "program", "name" } ] } ] }`), rebuilt per file when size or modified time differ; unreadable folders skipped and reported; raises `Changed` on the UI thread
- [X] T030 [US1] Register `ISoundFontLibrary` as a singleton and start `ScanAsync()` at start-up in `src/managed/Nota.App/App.axaml.cs`, next to the `IMosaicPacks` registration and scan
- [X] T031 [US1] Browser rows in `src/managed/Nota.Presentation/ViewModels/BrowserViewModel.cs`: add `string? SoundFontPath` to `BrowserItem`; `LibraryKey` returns `sf:<file name, lower-case>` when `SoundFontPath` is set; inject `ISoundFontLibrary?` in the constructor; `RebuildSoundFontRows()` (called from `Rebuild()` and on `Changed`) adds one `BuiltinInstrument` row per Playable entry with `BuiltinKind = 21`, `Name = DisplayName`, `Sub = "SoundFont"` (or `"SoundFont · <folder name>"` when two rows share a name), `DeviceCategory = "Samplers"`, a semantic descriptor (role `sampler`, aliases `soundfont sf2` + file and preset name tokens), then `RebuildDeviceTabs()`
- [X] T032 [US1] Insertion in `src/managed/Nota.Presentation/DeviceInsertService.cs`: widen the `item.BuiltinKind is >= 0 and <= 20` guard to 21; after `_tracks.AddInstrument(InstrumentKind.SoundFont)` and after `TrySetBuiltinInstrument(21)` on an existing instrument track, apply `SoundFontState { Path = item.SoundFontPath, Bank = -1, Program = -1 }` with default params via the plugin-state setter; status text uses the file's display name
- [X] T033 [US1] Card placeholder so the device tab shows something during US1: register `[21] = new SoundFontInstrumentCard()` in `src/managed/Nota.App/DeviceCards/InstrumentCardFactory.cs` with a minimal `src/managed/Nota.App/DeviceCards/Instruments/SoundFontInstrumentCard.cs` showing the file name and status line (loading %, missing, unplayable reason) — completed in US2
- [X] T034 [US1] Verify the palette lists SoundFont rows (it reads `BrowserViewModel.InstrumentTree` in `src/managed/Nota.Presentation/PaletteProviders.cs`) and that `--palette` smoke checks still pass; fix any check that assumes every `BuiltinInstrument` row has a `BuiltinDeviceCatalog` entry by handling rows with `SoundFontPath`
- [X] T035 [US1] (No change needed: the sweeps in `AuditionTests.cs`, `DeviceCopyTests.cs` and `InstrumentChainTests.cs` list their kinds explicitly, so kind 21 is never swept.) Resolve the smoke test's built-in device sweeps ("every built-in device auditions its default sound", render-speed check) for kind 21 in `tests/Nota.SmokeTest/Program.cs`: feed kind 21 a generated SF2, or decline it with a reason the way the Instrument Rack is declined
- [X] T036 [P] [US1] Add `21 => "SoundFont"` to the instrument name map in `src/managed/Nota.Remote/RemoteParams.cs`
- [X] T037 [P] [US1] Add `soundfont.*` and `browser.soundfont*` strings to `src/managed/Nota.Application/Localization/en.json` (and the localization allow-list `tests/Nota.SmokeTest/LocalizationAllowList.txt` if a check requires it)

**Checkpoint**: US1 works on its own — a file in the default folder is a playable instrument.

---

## Phase 4: User Story 2 — Shape the sound on the device card (Priority: P1)

**Goal**: The built-in card workflow: envelope panel (adjusting the file's envelopes), Volume, Pan, Tune; automation, controllers, save/reopen, duplicate, missing-file recovery.

**Independent Test**: Insert a SoundFont, change Release and Volume, draw a Volume lane, save, reopen → values and lane restored and audible (quickstart §3).

### Tests for User Story 2

- [X] T038 [P] [US2] Smoke tests in `tests/Nota.SmokeTest/SoundFontTests.cs`: neutral params render identically to the file's envelope (A/D/S/R at 0.5); Release at 1.0 lengthens the tail ×16 (measured decay time); every param round-trips through save → reopen, duplicate and preset (SC-006); a Volume automation lane changes the rendered level; the automation menu lists all eight params directly; missing file on reopen → status 3 with params kept, substitution by name from a SoundFont folder, and recovery after a new path is set (SC-008)
- [X] T039 [P] [US2] Extend the `--controllers` smoke check data: `soundfont` in `src/managed/Nota.Application/Controllers/DevicePageCatalog.cs` (`new(FocusSection.Instrument, 21, "soundfont")`) and `builtin:inst:soundfont` page 1 `Attack, Decay, Sustain, Release, Volume, Pan, Transpose, Fine` in `src/managed/Nota.Application/Controllers/DevicePages.json`

### Implementation for User Story 2

- [X] T040 [US2] Build the full card in `src/managed/Nota.App/DeviceCards/Instruments/SoundFontInstrumentCard.cs` per [contracts/ui.md](contracts/ui.md) § Device card: header (file name, tooltip with path + `INAM`), status line, the shared `EnvPanel` (`src/managed/Nota.App/DeviceCards/EnvPanel.cs`) driven by the `attack/decay/sustain/release` params with readouts from telemetry 8–15 ("0.42 s", "−6.0 dB", "×1.0"/"as file" at neutral, double-click resets to 0.5), and gauge knobs for Volume (dB), Pan (L/C/R), Transpose (st), Fine (cents); bind edits through `DeviceEditTarget`/`ctx` like `VoltInstrumentCard.cs`; S size (preset name, mini A D S R, Volume); follow `DESIGN.md` and the `nota-design` skill
- [X] T041 [US2] Add the 60 Hz live refresh for the card (status, progress, envelope playhead, output meter) via `nota_track_instrument_scope` telemetry, as other built-in cards do
- [X] T042 [US2] Persistence in `src/managed/Nota.Infrastructure/Persistence/ProjectService.cs`: widen the load guard `Kind: >= 0 and <= 20` to 21 so the generic state-blob path saves and restores SoundFont instruments; before applying a loaded SoundFont state whose path does not exist, ask `ISoundFontLibrary.FindByName(fileName, size)` and substitute the found path, adding a load-report warning (research R12)
- [X] T043 [US2] Presets: in `src/managed/Nota.Infrastructure/Persistence/PresetService.cs`, which captures built-in instruments as `doc.BuiltinKind` + `doc.Params` with per-kind extras (as `MosaicModel.Kind` adds `doc.MosaicProgram`), add a `SoundFontModel.Kind` extra that stores the source (path, bank, program) and restores it through the state blob on load, so a user preset of a SoundFont instrument brings back its file and preset as well as its params
- [X] T044 [US2] **Locate…** in the card: file picker filtered to `*.sf2`, starting in the first SoundFont folder; on pick, send a new state (new path, same bank/program and params) through the undoable state call
- [X] T045 [US2] Confirm the automation menu path `BuildBuiltinInstrumentAutoMenu` (`src/managed/Nota.App/ArrangementView.Automation.cs`) lists kind 21's params grouped (Envelope: A/D/S/R; Output: Volume/Pan; Pitch: Transpose/Fine); add the grouping entry if groups are declared per kind

**Checkpoint**: US1 + US2 — a SoundFont behaves like any built-in instrument on a track.

---

## Phase 5: User Story 3 — Pick a preset from a multi-preset file (Priority: P2)

**Goal**: A picker on the card lists every preset (bank, program, name); the choice switches the sound without clicks and is saved.

**Independent Test**: Insert a 3-preset generated file (or a GM SoundFont), pick another preset, play → it sounds; save/reopen → still selected (quickstart §4).

### Tests for User Story 3

- [X] T046 [P] [US3] Smoke tests in `tests/Nota.SmokeTest/SoundFontTests.cs`: a new instrument plays the first preset (lowest bank, then lowest program) and telemetry 4/5 report it; switching preset via state changes the rendered sample without a discontinuity in a held note (no sample-to-sample jump above a threshold); the choice survives save/reopen; a saved bank/program absent from the file falls back to the first preset with telemetry 3 = 0

### Implementation for User Story 3

- [X] T047 [US3] Preset picker in `src/managed/Nota.App/DeviceCards/Instruments/SoundFontInstrumentCard.cs`: list from `Sf2Header` (via `ISoundFontLibrary` entry, else read the file directly), rows `bank:program  name` (`000:004  Electric Piano 1`), a search box when more than 16 presets, current preset highlighted; selecting sends the same path with the new bank/program through the undoable state call; single-preset files show the name without a dropdown arrow
- [X] T048 [US3] Fallback notice on the card when telemetry 3 = 0: "Saved preset not found — playing <name>" (localized)

**Checkpoint**: US1–US3 work independently.

---

## Phase 6: User Story 4 — Manage SoundFont folders in Preferences (Priority: P2)

**Goal**: Preferences → Plug-ins gains a SoundFont folders block with the same workflow as the plug-in scan folders.

**Independent Test**: Add a folder with two SF2 files, Rescan → both appear; remove it, Rescan → both gone; tracks already using one keep playing (quickstart §5).

### Tests for User Story 4

- [X] T049 [P] [US4] (Done as `tests/Nota.UnitTests/SoundFont/SoundFontFoldersTests.cs` for the list edits and `tests/Nota.SmokeTest/SoundFontTests.cs` for rescans, since the unit tests do not reference Nota.Infrastructure.) adding a folder then rescanning adds its entries; removing it removes them; Restore defaults leaves only the default folder; an unreadable/missing folder is reported and skipped without throwing

### Implementation for User Story 4

- [X] T050 [US4] Create `src/managed/Nota.App/PreferencesWindow.SoundFonts.cs` and call it from the Plug-ins page in `src/managed/Nota.App/PreferencesWindow.Plugins.cs`, below the plug-in scan folders: title "SoundFont folders"; list (value font) with the "Default" tag and an "unreadable" note; **Add folder…** (folder picker), **Remove**, **Restore defaults**, **Rescan**; caption "Nota lists every .sf2 file in these folders and their subfolders as an instrument."; status "Searching N folders…" → "Found N SoundFonts" (+ "M files couldn't be read") — same layout and controls as the plug-in block ([contracts/ui.md](contracts/ui.md))
- [X] T051 [US4] Persist folder edits to `Settings.SoundFontFolders` (`settings.Save()`) and trigger `ISoundFontLibrary.ScanAsync()` on Rescan; browser rows update through `Changed`
- [X] T052 [US4] Add `preferences.soundfont_*` strings to `src/managed/Nota.Application/Localization/en.json`; if the headless Preferences checks enumerate page sections (`tests/Nota.ModularUiTest`), add the new block there

**Checkpoint**: all four stories work independently.

---

## Phase 7: Polish & Cross-Cutting Concerns

- [X] T053 [P] (Done in US1 through `RackChainRules`, which every rack drop path checks; the add menus are fixed lists without SoundFonts; unit test `StaysOutOfRacks`.) Rack exclusion (FR-008): skip rows with `SoundFontPath` in the Instrument Rack "add chain" menu (`src/managed/Nota.App/DeviceCards/Rack/RackCard.Chains.cs`) and the Drum Rack "add pad" menu (`src/managed/Nota.App/DeviceCards/Rack/RackCardView.Drum.cs`), and refuse a drop of a SoundFont row onto a rack chain/pad with a localized status message
- [X] T054 [P] Performance check (SC-005): add a 32-voice SoundFont render case alongside the existing built-in render-speed smoke check and confirm per-voice cost is in line with Nota Sampler; profile and fix if not
- [X] T055 [P] Discovery timing (SC-002): a unit/smoke check that scanning 100 generated files completes well within 5 s and the index makes a second scan near-instant
- [ ] T056 Run every scenario in [quickstart.md](quickstart.md) by hand with real SoundFonts (single-preset, General MIDI set, a large > 300 MB file) and note results in `specs/134-soundfont-instruments/verification.md`

### Nota closing tasks *(PR gates)*

- [ ] T057 Run `scripts/build-win.ps1` (and CI's Linux/macOS builds via the PR) until native + managed + smoke test are green
- [X] T058 AGPL-3.0-only SPDX two-line header on every new source file (C++, C#, test helpers)
- [X] T059 New dependency: N/A — the reader and engine are in-tree (FR-023); confirm nothing was added to `LICENSES/third-party.md`
- [X] T060 `CHANGELOG.md` `[Unreleased]` → Added: SoundFont (SF2) instruments, folders in Preferences → Plug-ins, preset picker (Refs #1076)
- [ ] T061 FEATURES.md via the `nota-features` skill; user docs via the `nota-docs` skill (clone the sibling `../nota-docs` repo first — it is not on this machine); shortcuts: N/A
- [X] T062 Engine behaviour change → smoke test extended (T025, T038, T046): confirm all SoundFont checks run in `scripts/build-win.ps1`
- [ ] T063 Final native gates: `clang-format -i` on every modified native file, `test_headers_compile` green, every file in `instruments/soundfont/` < 400 lines, `dev-asan` run of `catch2_test_devices_soundfont`
- [ ] T064 Run `/speckit-converge` until it reports **Converged**

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)** → **Foundational (Phase 2)** → user stories → **Polish (Phase 7)**.
- Foundational blocks every story: they all need a kind-21 instrument and the managed state/model.

### User Story Dependencies

- **US1 (P1)**: after Foundational. Delivers the MVP.
- **US2 (P1)**: after Foundational; uses T033's card file (extends it). Independently testable through the C ABI without US1's browser rows.
- **US3 (P2)**: after Foundational; adds to the US2 card file (T047 after T040).
- **US4 (P2)**: after US1's library (T027–T029); independent of US2/US3.

### Within Each Story

- Tests first (see them fail), then models → services → UI → integration.
- Native: T009 → T010 → T011 → T013 → T014 → T015 → T016 (T012 in parallel with T009–T011).

### Parallel Opportunities

- Phase 1: T003, T004, T005 in parallel after T001–T002.
- Phase 2: tests T006–T008 together; T012, T020, T021, T022, T024 in parallel with the native chain.
- After Phase 2: US1 (browser/library) and US2 (card/persistence) touch different files except the card file (T033 then T040), so they can proceed side by side; US4 can start once T027–T029 land.
- Phase 7: T053, T054, T055 in parallel.

## Parallel Example: User Story 1

```text
Task: "T025 Smoke tests in tests/Nota.SmokeTest/SoundFontTests.cs"
Task: "T026 Unit tests in tests/Nota.UnitTests/SoundFont/SoundFontLibraryTests.cs"
Task: "T027 SoundFontFolders in src/managed/Nota.Application/Settings.cs"
Task: "T028 ISoundFontLibrary port and entry records"
Task: "T036 RemoteParams name" · "T037 en.json strings"
```

## Implementation Strategy

### MVP first (US1)

1. Phase 1 + Phase 2 → a kind-21 instrument that plays a file.
2. Phase 3 (US1) → files in the default folder are instruments in the browser.
3. **Stop and validate** with quickstart §2.

### Incremental delivery

1. + US2 → the full built-in card workflow, persistence, missing files.
2. + US3 → preset picker for GM sets.
3. + US4 → folder management in Preferences.
4. Polish and PR gates. Each step can be its own commit (`Refs #1076`); the PR closes #1076.

## Notes

- [P] tasks = different files, no dependency on an incomplete task.
- Not built on Nota Mosaic: no task touches Mosaic code.
- Out of scope (do not implement): Instrument Rack chains / Drum Rack pads, SF3, modulators, LFOs, modulation envelope, per-zone filter, chorus/reverb sends, MPE, folder watching.
- **Engine final gates** (whenever native code under `src/native/nota.engine/` is edited): `clang-format -i` on all modified C/C++ files; `< 180`-line self-contained public `Engine::*` headers (`test_headers_compile`); `> 400`-line device decomposition (no `> 1,000`-line monoliths); `NOTA_STRICT_WARNINGS_AS_ERRORS=ON` + `dev-asan`; clean `clangd` include diagnostics.

## Phase 8: Convergence

- [X] T065 Add a smoke check that automating a SoundFont control (e.g. Volume) changes the rendered level and that automation round-trips through save and reopen, in `tests/Nota.SmokeTest/SoundFontTests.cs`, per FR-024 / SC-006 (partial)
- [X] T066 Bring the spec and contract wording for the envelope controls in line with the behaviour the user asked for (absolute 0–3 s log-scale times and an absolute sustain level, seeded from the file's representative zone so an untouched instrument sounds as the file defines; Decay is the time to reach the sustain level), in `specs/134-soundfont-instruments/spec.md` FR-018 and `contracts/ui.md`, per FR-018 (contradicts)
- [X] T067 (Done as the engine test "ten tracks of one file share one copy of its samples", through telemetry slot 22, the count of holders of the loaded samples.) Add a smoke check that ten tracks of one file share one loaded bank (telemetry or RAM estimate), per FR-013 / SC-004 (partial)
- [X] T068 Add a check that a stereo pair (linked left/right samples) renders different left and right channels, in `src/native/nota.engine/tests/devices/test_devices_soundfont.cpp`, per FR-010 (partial)
- [X] T069 Add catch2 reader tests for each broken variant's unplayable reason (not SF2, truncated, SF3, inconsistent records) and region tests for generator resolution, root key, tuning, attenuation, pan and loop offsets, per T006 / T007 / SC-007 (partial)
- [ ] T070 Build the engine with `NOTA_STRICT_WARNINGS_AS_ERRORS=ON` (dev preset) and run `catch2_test_devices_soundfont` under `dev-asan`, per T023 / T063 (partial)
- [ ] T071 Update the user documentation in the sibling `nota-docs` repository (EN + RU) through the `nota-docs` skill, per FR-025 / T061 (missing)
- [ ] T072 Run the quickstart scenarios by hand with real SoundFonts (single preset, General MIDI set, a file over 300 MB) and record results in `specs/134-soundfont-instruments/verification.md`, per T056 / SC-001 / SC-003 (missing)
