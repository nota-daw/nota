---

description: "Task list for SoundFonts in Nota Mosaic"
---

# Tasks: SoundFonts in Nota Mosaic

**Input**: Design documents from `specs/138-mosaic-soundfonts/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md)

**Tests**: Included. Constitution IV requires engine changes to be covered by the smoke
test, and the plan names Catch2, unit and smoke coverage for each story.

**Organization**: By user story (spec priorities). Work continues on branch
`134-soundfont-instruments` (PR #1307).

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: US1–US5 from spec.md

---

## Phase 1: Setup

**Purpose**: Make room for the Mosaic SF2 code next to the existing Mosaic sources.

- [X] T001 Create `src/native/nota.engine/modules/devices/src/instruments/mosaic/Sf2Samples.h` and `Sf2Samples.cpp` (SPDX headers, empty namespace `nota::mosaic`) and add them to `src/native/nota.engine/modules/devices/CMakeLists.txt`
- [X] T002 [P] Create `src/native/nota.engine/tests/devices/test_devices_mosaic_sf2.cpp` (SPDX header, one placeholder `TEST_CASE`) and register it in `src/native/nota.engine/tests/devices/CMakeLists.txt` next to the soundfont tests
- [X] T003 [P] Create empty `src/managed/Nota.Application/Instruments/Mosaic/Sf2Importer.cs` and `Sf2Zones.cs` (SPDX headers, namespace `Nota.Application.Mosaic`) and `tests/Nota.UnitTests/SoundFont/Sf2ImporterTests.cs`

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: The program-text additions every story relies on
([contracts/program-text.md](contracts/program-text.md)).

- [X] T004 Add `FileSamples` (per file SF2 sample index, −1 = audio file) and `SourcePreset` (`(int Bank, int Program)?`) to `src/managed/Nota.Application/Instruments/Mosaic/MosaicProgram.cs`; write `file <ref> sf2=<index>` when ≥ 0 and `source sf2 <path> <bank>:<program>`; parse both back; keep `Clone()` and `Single()` consistent
- [X] T005 [P] Unit tests for the text round trip (audio-only program unchanged byte for byte; SF2 program with `sf2=` keys and preset survives write → parse → write) in `tests/Nota.UnitTests/SoundFont/Sf2ImporterTests.cs`
- [X] T006 Parse the optional `sf2=` key on `file` records into a per-file sample index (`Program::sf2Index`, −1 default) in `src/native/nota.engine/modules/devices/src/instruments/mosaic/MosaicProgram.cpp` / `MosaicProgram.h`; document it in the grammar comment

**Checkpoint**: Programs can name SF2 samples on both sides; nothing reads them yet.

---

## Phase 3: User Story 1 - Play an SF2 file in Nota Mosaic (Priority: P1) 🎯 MVP

**Goal**: A Mosaic loaded with an SF2 preset plays its zones from the file.

**Independent Test**: Import a single-preset SF2 into a Mosaic (unit/MCP path), play notes
across keys and velocities; pitches, layers and loops match the file.

### Tests for User Story 1

- [X] T007 [P] [US1] Catch2: `Sf2Samples` reads sample N's frames (16-bit and with `sm24`), rejects ROM / SF3 / out-of-range indices, from files built with `src/native/nota.engine/tests/devices/Sf2TestFiles.h`, in `test_devices_mosaic_sf2.cpp`
- [X] T008 [P] [US1] Catch2: a Mosaic given a program with `sf2=` refs loads, reaches ready, and renders the expected pitch for a zone; a bad index counts as missing while the rest plays, in `test_devices_mosaic_sf2.cpp`
- [X] T009 [P] [US1] Unit tests for `Sf2Importer`: key/velocity intersection, root override, coarse + fine + pitch correction → cents, attenuation → dB, pan /500, start/end/loop offsets with coarse, sample modes, exclusive class → `excl`/`off`, global zones, linked stereo → two panned zones, skipped zones counted, in `tests/Nota.UnitTests/SoundFont/Sf2ImporterTests.cs` (port the cases from `src/native/nota.engine/tests/devices/test_devices_soundfont.cpp`)
- [X] T010 [P] [US1] Unit tests for the report and envelope (FR-003, FR-003a): the first played zone's volume envelope → Attack/Decay/Sustain/Release seconds, `initialFilterFc` → `CutoffHz`, `otherEnvelope` / `modulators` / `vibLfo` / `modLfo` / `modEnv` / `keynumTo*` / `effects` / `scaleTuning` / `releaseLoop` counted, in `Sf2ImporterTests.cs`

### Implementation for User Story 1

- [X] T011 [US1] Implement `Sf2Samples` (chunk walk, `shdr` table, `sdta` offsets, read one sample's frames to a mono `SampleBuffer` with its rate; open each file once for a batch of indices) from PR #1307's `Sf2Reader`, in `src/native/nota.engine/modules/devices/src/instruments/mosaic/Sf2Samples.{h,cpp}`
- [X] T012 [US1] Make `mosaic::loadProgram` read `sf2=` files through `Sf2Samples` (grouped by path), key the cache `path#index`, and set `diskBytes` to the sample's byte length, in `src/native/nota.engine/modules/devices/src/instruments/mosaic/MosaicProgram.cpp`
- [X] T013 [US1] Run `clang-format -i` on the T011–T012 files and the T007–T008 test file
- [X] T014 [US1] Implement `Sf2Zones` (read `phdr/pbag/pgen/inst/ibag/igen/shdr` via a C# reader built on `src/managed/Nota.Application/Instruments/SoundFont/Sf2Header.cs`; merge global + local zones; preset adds to instrument; range intersection) in `src/managed/Nota.Application/Instruments/Mosaic/Sf2Zones.cs`
- [X] T015 [US1] Implement `Sf2Importer.Import(path, bank, program, toRef)` → `SfzResult` (Mosaic program with one group per SF2 instrument, one zone per SF2 zone, `SourceKind = "sf2"`, `SourcePreset`, `FileSamples`; report per data-model.md; first-played-zone envelope and cutoff) in `src/managed/Nota.Application/Instruments/Mosaic/Sf2Importer.cs`; reuse `SfzImporter.ParamsFrom` for the parameters
- [X] T016 [US1] Show "SF2" as the source tag and the SF2 import report banner (as for SFZ) in `src/managed/Nota.App/DeviceCards/Instruments/MosaicInstrumentCard.cs` (`SourceTagOf`, `ShowBanner`) — placement only, no new code blocks in this 1,450-line file beyond the switch arm and condition
- [X] T017 [US1] Smoke: a Mosaic track given an imported SF2 program renders non-silent audio at the expected pitch, in `tests/Nota.SmokeTest/SoundFontTests.cs` (replace the kind-21 playback checks)

**Checkpoint**: An SF2 preset plays in Mosaic; MVP.

---

## Phase 4: User Story 2 - SoundFonts listed in the Browser (Priority: P1)

**Goal**: Every `.sf2` / `.sfz` in the Browser sample folders is a Files-tab row and a
top-level instrument row that opens Mosaic; `.sf2` drops on the card/Arrangement work.

**Independent Test**: Folder with two `.sf2` and one `.sfz` added to the Browser; three
Files-tab rows; each inserts a Mosaic with the file loaded.

### Tests for User Story 2

- [X] T018 [P] [US2] Unit tests: SoundFont file classification and Files-tab rows in `tests/Nota.UnitTests/Browser/SoundFontBrowserTests.cs`; library `.sfz` / playable `.sf2` in `tests/Nota.SmokeTest/SoundFontLibraryTests.cs`
- [X] T019 [P] [US2] Smoke: inserting a Browser SoundFont row (new track, replace instrument, into a rack chain) creates Nota Mosaic with the file's program; SFZ rows go through `SfzImporter`; preview plan loads the file, in `tests/Nota.SmokeTest/SoundFontMosaicTests.cs`

### Implementation for User Story 2

- [X] T020 [US2] Add `Format` (`Sf2` / `Sfz`) to `SoundFontEntry` in `src/managed/Nota.Application/Ports/ISoundFontLibrary.cs` and scan `*.sfz` (top-level programs, via `SfzImporter.TopLevel` rules) in `src/managed/Nota.Infrastructure/SoundFonts/SoundFontLibrary.cs`
- [X] T021 [US2] Browser rows: keep them at the top of the instruments list, tag "SF2" / "SFZ", item kind inserts Mosaic (`BuiltinKind = MosaicModel.Kind`, carrying the file path and format), in `src/managed/Nota.Presentation/ViewModels/BrowserViewModel.cs`
- [X] T022 [US2] Replace `ApplySoundFont` with importing the file into the new / replaced Mosaic (SF2 → `Sf2Importer` first preset, SFZ → `SfzImporter`) off the UI thread, then set the program and `ParamsFrom` parameters; same for rack chains, in `src/managed/Nota.Presentation/DeviceInsertService.cs`
- [X] T023 [P] [US2] (reworked) No SoundFont folders preference: SoundFonts scan the Browser's sample folders and appear in the Files tab; T023's Preferences hint and `PreferencesWindow.SoundFonts.cs` were retired

**Checkpoint**: Soundfonts are reachable from the browser and open in Mosaic.

---

## Phase 5: User Story 3 - Choose a preset from a multi-preset SF2 (Priority: P2)

**Goal**: A searchable preset picker in Mosaic; switching never cuts sounding notes.

**Independent Test**: Multi-preset SF2 in Mosaic; hold a note; pick another preset; the
held note rings on; new notes use the new preset; the choice survives save/reload.

### Tests for User Story 3

- [X] T024 [P] [US3] Catch2: while a new program (new files) loads, the old one keeps playing; a voice whose sample left the program rings to its end; no new voice uses the old program once the new one is ready; the retired program is freed after the orphans end, in `src/native/nota.engine/tests/devices/test_devices_mosaic_sf2.cpp`
- [X] T025 [P] [US3] Smoke: switch preset with a note held → output continues without a gap; program text shows the new `source sf2 … b:p`, in `tests/Nota.SmokeTest/SoundFontTests.cs`

### Implementation for User Story 3

- [X] T026 [US3] `live()` returns the last ready program while the newest loads (track it in `Mosaic` as an atomic pointer updated when a program becomes ready), in `src/native/nota.engine/modules/devices/src/instruments/mosaic/Mosaic.{h,cpp}`
- [X] T027 [US3] On a program change, keep voices whose buffer left the program (set `zone = -1`); publish the orphan-voice count in an atomic from `render`; `reap()` keeps retired programs while it is non-zero, in `Mosaic.{h,cpp}` (AR-6: no allocation, lock or free on the audio thread)
- [X] T028 [US3] Run `clang-format -i` on the T026–T027 files and T024's test file
- [X] T029 [US3] Move `src/managed/Nota.App/DeviceCards/Instruments/SoundFontPresetPicker.cs` to `src/managed/Nota.App/DeviceCards/Mosaic/Sf2PresetPicker.cs`; point it at a Mosaic program (list from `Sf2Header.Read(path)`, filter by name or number, choice re-imports via `Sf2Importer`, keeps the program name, one undo step, shows the report)
- [X] T030 [US3] Place the picker in the Mosaic card header strip for SF2 programs with more than one preset (where `ArticulationPicker()` sits), in `MosaicInstrumentCard.cs` — one call, no logic
- [X] T031 [US3] Update `tests/Nota.ArchitectureTests/Inventory/devices.tsv`: retire the `SoundFontPresetPicker.cs` row (`disposition moved:` to the new row) and add `src/managed/Nota.App/DeviceCards/Mosaic/Sf2PresetPicker.cs` (`Sf2PresetPicker`, `030-mosaic`, `added`, `unreviewed`)

**Checkpoint**: Banks are fully usable; preset switches are seamless.

---

## Phase 6: User Story 4 - Saved, moved and shared like any Mosaic program (Priority: P2)

**Goal**: Save/reload, user presets, racks, pads, duplication, relink, shared memory.

**Independent Test**: Save a project with an SF2 Mosaic on a track and in a rack chain,
move the `.sf2` to another SoundFont folder, reopen; both play the same preset.

### Tests for User Story 4

- [X] T032 [P] [US4] Unit tests: relink rewrites every `file … sf2=` ref and the `source` path when the old path is missing and a same-name file exists in a SoundFont folder (size match first); leaves the program alone when nothing matches, in `tests/Nota.UnitTests/SoundFont/Sf2ImporterTests.cs` (or `SoundFontRelinkTests`)
- [X] T033 [P] [US4] Catch2: two Mosaics with the same `sf2=` refs share one buffer per sample (cache by `path#index`), in `test_devices_mosaic_sf2.cpp`
- [X] T034 [P] [US4] Smoke: save / reload keeps file, preset and settings; user preset round trip; duplicate track; Drum Rack pad; relink after a move; missing file leaves the device silent with its settings, in `tests/Nota.SmokeTest/SoundFontRelinkTests.cs` and `SoundFontTests.cs`

### Implementation for User Story 4

- [X] T035 [US4] Relink helper: given a program with `source sf2 <path>` whose path is missing, find the file via `SoundFontRelink` and rewrite the refs, in `src/managed/Nota.Infrastructure/SoundFonts/SoundFontRelink.cs`
- [X] T036 [US4] Call it for Mosaic programs (tracks and rack chains) on project load and preset apply, replacing the kind-21 relink, in `src/managed/Nota.Infrastructure/Persistence/ProjectService.cs`, `ProjectStore.cs` and `PresetService.cs`
- [X] T037 [US4] Missing SF2 source: the card's existing missing-source banner offers **Locate…** (file dialog filtered to `.sf2`) and applies the same rewrite, in `MosaicInstrumentCard.cs` (banner condition) and a small helper beside `Sf2PresetPicker.cs`

**Checkpoint**: SF2 Mosaics behave like every other Mosaic program across the app.

---

## Phase 7: User Story 5 - The separate SoundFont instrument is gone (Priority: P3)

**Goal**: No kind 21 anywhere (FR-014, SC-006).

**Independent Test**: Device list, browser and MCP show no standalone SoundFont device;
all builds and tests pass without it.

### Tests for User Story 5

- [X] T038 [P] [US5] Smoke: the built-in instrument list and MCP device listings contain no "SoundFont" kind, in `tests/Nota.SmokeTest/SoundFontTests.cs`

### Implementation for User Story 5

- [X] T039 [US5] Delete `src/native/nota.engine/modules/devices/src/instruments/soundfont/` (instrument, voice, regions, params, bank, `Sf2Reader` after T011 took what it needs) and its entries in `modules/devices/CMakeLists.txt`, `src/Registration.cpp`, `src/DeviceIds.cpp`, `include/nota/devices/DeviceIds.h`
- [X] T040 [US5] Remove `nota_engine_add_soundfont_track` from `modules/c_abi/include/nota/nota_engine.h` and `modules/c_abi/src/nota_engine_track.cpp`, and its import in `src/managed/Nota.Engine/Interop/NativeMethods.Tracks.cs` / `TrackCollection.Editing.cs`
- [X] T041 [US5] Delete `test_devices_soundfont.cpp`, `test_devices_soundfont_robust.cpp`, `SoundFontTestSupport.h` (keep `Sf2TestFiles.h`) and their CMake entries in `src/native/nota.engine/tests/devices/`; revert the `test_devices.cpp` kind-count change
- [X] T042 [US5] Remove kind 21 from the managed side: `SoundFontModel.cs`, `Instruments/SoundFont/SoundFontState.cs`, `Displays/DeviceDisplays.SoundFont.cs` (+ its registration in `DeviceDisplays.cs`), the `DevicePages.json` / `DevicePageCatalog.cs` entries, `RackChainRules.cs`, `Nota.Remote/RemoteParams.cs`, `InstrumentCardFactory.cs`, `MainWindow.Recent.cs`, and unused `en.json` keys
- [X] T043 [US5] Delete `src/managed/Nota.App/DeviceCards/Instruments/SoundFontInstrumentCard.cs`; mark its `devices.tsv` row `retired`
- [X] T044 [US5] Delete `tests/Nota.UnitTests/SoundFont/SoundFontStateTests.cs` and kind-21-only smoke files (`SoundFontAutomationTests.cs`, `SoundFontSpeedTests.cs` → fold the load-speed check into a Mosaic SF2 check for SC-002); update `tests/Nota.SmokeTest/Program.cs` and `LocalizationAllowList.txt`
- [X] T045 [US5] Run `clang-format -i` on every native file touched in this phase

**Checkpoint**: One sampler.

---

## Phase 8: Polish & Cross-Cutting Concerns

- [X] T046 [P] MCP `import_sf2(path, trackId, preset)` and `read_mosaic` reporting `source: "sf2"` + preset, per [contracts/mcp.md](contracts/mcp.md), in `src/managed/Nota.Mcp/Tools/MosaicTools.cs`; smoke check in `tests/Nota.SmokeTest/SoundFontTests.cs` (FR-015)
- [X] T047 [P] Smoke: ten Mosaic tracks on one `.sf2` hold its samples once (SC-005) and a ≈30 MB generated bank is ready within 3 s (SC-002), in `tests/Nota.SmokeTest/SoundFontTests.cs`
- [X] T048 Keep every touched file under 400 lines (split `SoundFontTests.cs` if needed, as `SoundFontRelinkTests.cs` was)
- [X] T049 Run [quickstart.md](quickstart.md) validation

### Nota closing tasks

- [X] T050 Run `scripts/build-win.ps1` until native + managed + architecture check + smoke test are green
- [X] T051 AGPL-3.0-only SPDX two-line header on every new source file
- [X] T052 New dependency: N/A (in-tree reader)
- [X] T053 Rewrite the `CHANGELOG.md` `[Unreleased]` SoundFont entry: SF2 in Nota Mosaic, Browser sample folders and Files-tab rows, card/Arrangement drops, SoundFont preview
- [X] T054 FEATURES.md via `nota-features`: SF2 joins the Nota Mosaic bullet, the standalone SoundFont bullet goes; docs pages (`nota-docs`) stay deferred as agreed; shortcuts N/A
- [X] T055 Engine behaviour change (Mosaic program switch, SF2 samples) covered by the smoke test (T017, T025, T034, T047)

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (1)** → **Foundational (2)** → user stories.
- **US1** needs Phase 2. **US2** needs US1 (rows import through `Sf2Importer`).
- **US3** needs US1 (picker re-imports); its engine part (T024, T026–T028) needs only Phase 2.
- **US4** needs US1; T036 needs T035.
- **US5** goes after US2 (rows stop creating kind 21) and US4 (relink no longer uses kind-21 state); T039 after T011.
- **Polish (8)** after the stories it checks.

### Within Each User Story

Tests first (they fail), then implementation, then `clang-format` for native edits.

### Parallel Opportunities

- T002, T003 in Setup.
- T005 with T006.
- US1 tests T007–T010 together; T011–T013 (native) alongside T014–T015 (managed).
- US3 engine (T024, T026–T028) alongside US2.
- T032–T034 together.
- T046, T047 together.

## Parallel Example: User Story 1

```text
T007 Catch2 Sf2Samples tests     | T009 Sf2Importer mapping tests
T008 Catch2 Mosaic sf2= tests    | T010 report / envelope tests
then
T011 → T012 → T013 (native)      | T014 → T015 (managed)
then T016, T017
```

## Implementation Strategy

### MVP First

Phases 1–3: an SF2 preset plays in Mosaic (via the unit-tested importer and the smoke
test). Stop and check by ear with MCP `import_sfz`-style flow or the smoke test.

### Incremental Delivery

US1 → US2 (browser, the user-facing entry point) → US3 (banks) → US4 (persistence) →
US5 (removal) → Polish. Each phase leaves the build green.

## Notes

- `MosaicInstrumentCard.cs` is 1,450 lines: add only placement calls there; logic goes in
  `src/managed/Nota.App/DeviceCards/Mosaic/`.
- Commit only when the user asks.
