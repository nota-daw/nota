# Tasks: Mixer Devices Section on Strips

**Input**: Design documents from `/specs/142-mixer-effects/`

**Prerequisites**: plan.md (required), spec.md (required), research.md, data-model.md, quickstart.md

**Tests**: The feature specification requires headless UI verification (spec.md Nota
Compliance Checklist / quickstart.md); test tasks are therefore included in every story
phase. No `Nota.SmokeTest` tasks — no engine behaviour changes (SC-005).

**Organization**: Tasks are grouped by user story to enable independent implementation and
testing of each story. Phase 1–2 are shared prerequisites; US1 is the MVP (rows + switches
+ sync). US2/US3/US4/US5 build on the section shell from US1.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: Which user story this task belongs to (e.g., US1, US2, US3)
- Include exact file paths in descriptions

## Path Conventions

- Managed app (C#): `src/managed/Nota.App/`
- Managed application: `src/managed/Nota.Application/`
- Tests: `tests/Nota.ModularUiTest/` (Avalonia headless)

---

## Phase 1: Setup

- [x] T001 Add the `mixer.add_device` string ("Add device") to `src/managed/Nota.Application/Localization/en.json` (alphabetical under `mixer.*`); reuse `main.devices` ("Devices") for the footer toggle label — do not add a duplicate key.
- [x] T002 [P] Add the `CHANGELOG.md` `[Unreleased]` Added entry for the Mixer Devices section (issue #478) and the `FEATURES.md` Mixer bullet; keep both terse.

## Phase 2: Foundational (blocking prerequisites for all user stories)

- [x] T003 Add `Devices` (regular 84, compact 14) to `StripMetrics` and the `DevicesH` accessor, `_devicesVisible`/`_devicesAuto`/`_devicesPinned` fields, `_devicesSections` list, `_paintDevicesToggle`, and `DevicesShown` in `src/managed/Nota.App/MixerView.cs`; clear `_devicesSections` in `Refresh()` and add `DevicesH` to `NaturalContentHeight` (not `MinContentHeight`).
- [x] T004 Create `src/managed/Nota.App/MixerView.Devices.cs` (AGPL SPDX header, `partial class MixerView`) with the row model from data-model.md: `StripDeviceKind` (Midi/Instrument/Audio), `StripDeviceRow` (TrackId, Kind, Index, Identity, Name, IsPlugin, HasSwitch, Bypassed, NameText, Switch), `StripDeviceSection` (TrackId, Compact, Rows, Body, AddSlot), a `ReadChain(int trackId)` helper returning rows in signal-flow order (MIDI via `MidiEffectCount`/`GetMidiEffectName`/`GetMidiEffectIdentity`/`IsMidiEffectBypassed`; instrument via `GetAudioEffectName(-1)`/`InstrumentId`/`InstrumentPluginId`, `HasSwitch = false`; audio via `AudioEffectCount`/`AudioEffectAt`/`GetInfo`/`IsAudioEffectBypassed`), and a `Signature()` for change detection.
- [x] T005 Wire `public event Action<DeviceAddress>? DevicePicked;` into `MixerView` (same file, `Nota.Application.Controllers` using) and subscribe in `src/managed/Nota.App/MainWindow.Mixer.cs`: plug-in rows → `Devices.OpenPluginEditor(index)` (`-1` for the instrument); built-in rows → `ShowDevices(trackId)` then `_deviceChain.SelectAddress(address)`; the add-slot sentinel → `ShowDevices(trackId)` only.
- [x] T006 Add a `Devices` entry to `StripSync` (`List<StripDeviceSection>?` per track) in `src/managed/Nota.App/MixerView.cs`, and call `FollowDevices()` from `UpdateMeters()` after `FollowStrips()`. `FollowDevices()` rebuilds a section only when its `Signature()` differs, otherwise repaints changed `Bypassed` flags; skip folded (invisible) strips.

## Phase 3: User Story 1 — A/B a device without leaving the Mixer (Priority: P1) 🎯 MVP

**Goal**: Every non-master strip shows a Devices section with a switch per bypassable
device, dimmed when bypassed, synced with the device chain / undo / MCP / project load.

**Independent Test**: Project with an instrument track (1 MIDI effect + 2 audio effects,
one bypassed) and a 5-effect audio track. Open the Mixer: rows appear in signal-flow
order, instrument name-only; flip a switch → row dims and the device-chain power button
shows bypassed; undo restores both; no strip moves.

- [x] T007 [US1] Build the regular Devices section in `src/managed/Nota.App/MixerView.Devices.cs`: `Border` of height `DevicesH` (84) with a `ScrollViewer` (3 rows of 18 px) above a pinned dashed "Add device" slot; row = `Grid` (name `TextBlock` ellipsised + `ToggleSwitch`); insert it in `Strip()` after `PanRow` and before `FaderRow` in `src/managed/Nota.App/MixerView.cs`; register the body in `_devicesSections`.
- [x] T008 [US1] Wire switch flips in `MixerView.Devices.cs`: on `ToggleSwitch.Changed`, re-read track availability and chain bounds, then `SetMidiEffectBypassed(di, …)` or `SetAudioEffectBypassed(di, …)` (the exact calls `DeviceChainView.Shell.cs` uses); repaint the row immediately. Verify (do not re-implement) that undo follows from the engine's bypass history as it does for the device-chain power button.
- [x] T009 [US1] Paint bypass state in `MixerView.Devices.cs`: `Switch.IsOn = !Bypassed`; bypassed name foreground = `NotaPalette.TextDisabled`, enabled = secondary text; never use `shell: true` (accent, not grey). Master strip gets no section (do not touch `MasterStrip()`).
- [x] T010 [US1] Create `tests/Nota.ModularUiTest/MixerDevicesChecks.cs` (AGPL header, headless `MainWindow` pattern from `AppearanceChecks`): build a project with an instrument track + audio track, open the Mixer, assert row order (MIDI → instrument → audio), instrument has no switch, a bypassed row is dimmed, and flipping a switch changes `IsAudioEffectBypassed` / `IsMidiEffectBypassed` in the engine.
- [x] T011 [US1] Extend `MixerDevicesChecks.cs`: bypass a device through `DeviceChain.SetAudioEffectBypassed` (the MCP/undo path) and assert the Mixer row follows on the next UI tick without `Refresh()`; assert a rack appears as a single row.

## Phase 4: User Story 2 — Long chains scroll inside the strip (Priority: P1)

**Goal**: A fixed-height section scrolls inside the strip; the fader never moves; the
"Add device" slot stays pinned.

**Independent Test**: 5-effect track, Mixer shortened to 2 visible rows: all 5 rows
reachable by scrolling, fader position/height unchanged, slot pinned at the bottom.

- [x] T012 [US2] Make the row list scrollable inside the section only in `src/managed/Nota.App/MixerView.Devices.cs`: `ScrollViewer` with `HorizontalScrollBarVisibility="Disabled"`, `ScrollChanged` fade cue only when content overflows; keep the slot outside the scroller (pinned). Ensure the strip's own `ClipToBounds` does not clip the scroller.
- [x] T013 [US2] Add headless checks to `tests/Nota.ModularUiTest/MixerDevicesChecks.cs`: a 5-row section has fixed `Body.Height == DevicesH`, all 5 rows are reachable through the scroller, and the slot remains visible at the bottom after scrolling to the end.
- [x] T014 [US2] Verify the chain-change edge case in `MixerDevicesChecks.cs`: remove a device from the Devices panel while the Mixer is open — the row disappears on the next tick; flipping a switch for a device removed under the flip is a no-op (no exception).

## Phase 5: User Story 3 — Hide the section, or let it auto-hide when short (Priority: P2)

**Goal**: Footer "Devices" toggle hides the section everywhere; height adaptation hides
Devices before I/O and Sends; pinning restores it with vertical strip-row scroll.

**Independent Test**: Toggle off → strips match the pre-feature layout. Drag the Mixer
shorter with it on → Devices disappears before I/O/Sends and the fader keeps comfort
height.

- [x] T015 [US3] Add the footer "Devices" toggle via the existing `SectionToggle` helper in `src/managed/Nota.App/MixerView.cs` `Footer()` (label `Loc.T("main.devices")`), wired to `_devicesVisible`/`_devicesPinned` + `FitHeight()`.
- [x] T016 [US3] Extend `FitHeight()` in `src/managed/Nota.App/MixerView.cs`: compute `devicesFits` first, set `_devicesAuto`, apply `IsVisible = DevicesShown` to `_devicesSections`, and include `(_devicesPinned && _devicesAuto)` in the vertical-scroll condition; repaint the toggle via `_paintDevicesToggle`.
- [x] T017 [US3] Add headless checks to `tests/Nota.ModularUiTest/MixerDevicesChecks.cs`: toggle off hides all sections; shrinking the Mixer hides Devices before I/O and Sends (assert `_devicesAuto` / section visibility and fader height stays ≥ `FaderComfort`); pinning shows it again.

## Phase 6: User Story 4 — Open the device from its row (Priority: P2)

**Goal**: Double-clicking a row (except the switch) opens the plug-in editor or the
Devices panel with the built-in selected; single clicks do nothing; the slot opens the
Devices panel to add.

**Independent Test**: Double-click a built-in row → Devices panel on that device;
double-click a plug-in row → editor opens; single-click → nothing; slot click → Devices
panel; switch flip → nothing opens.

- [x] T018 [US4] Add double-click handling in `src/managed/Nota.App/MixerView.Devices.cs`: `PointerPressed` with `ClickCount == 2` on the row (not on the `ToggleSwitch`, which marks its press handled) raises `DevicePicked` with the row's `DeviceAddress` (`FocusSection.Midi`/`Instrument`/`Audio`, chain index, `Rack = null`); single clicks are no-ops. The "Add device" slot raises the add sentinel on single click.
- [x] T019 [US4] Add headless checks to `tests/Nota.ModularUiTest/MixerDevicesChecks.cs`: double-click a built-in row → `DeviceChainView` shows the track and selects the device; single-click → no panel change; clicking the slot → Devices panel opens for the track.

## Phase 7: User Story 5 — Compact strips keep one device row (Priority: P3)

**Goal**: Compact (72 px) strips show a fixed 14 px row with the first audio effect (or a
dashed slot when there are no audio effects); meters stay aligned.

**Independent Test**: Compact Mixer with tracks of 0 / 1 / 3 audio effects (plus MIDI
effects / an instrument): every strip shows a 14 px row, meters aligned, flipping the
shown switch bypasses that effect.

- [x] T020 [US5] Build `CompactDevicesRow(int id)` in `src/managed/Nota.App/MixerView.Devices.cs`: a 14 px `Border` showing only the first audio effect (name + `ToggleSwitch`), or a dashed empty slot when the chain has no audio effects; insert it in `CompactStrip()` after `CompactPanRow` in `src/managed/Nota.App/MixerView.Compact.cs`; register in `_devicesSections`.
- [x] T021 [US5] Keep compact alignment in `src/managed/Nota.App/MixerView.Devices.cs` / `MixerView.Compact.cs`: when the footer Devices toggle is off, compact strips keep a 14 px empty slot (never collapse the row); when auto-hidden, hide with the other sections. Master compact strip gets no Devices row.
- [x] T022 [US5] Add headless checks to `tests/Nota.ModularUiTest/MixerDevicesChecks.cs`: compact strips of mixed chains all measure the same strip height; the shown row is the first audio effect even with MIDI effects / an instrument present; flipping it bypasses that effect; toggle-off keeps a 14 px slot.

## Phase 8: Polish & Cross-Cutting Concerns

- [ ] T023 [P] Update the design mockup `specs/142-mixer-effects/mockups/effects.template.html` to the clarified spec: MIDI effects + instrument rows in signal-flow order, instrument name-only, double-click note, "Devices" / "Add device" labels; rebuild with `python3 specs/142-mixer-effects/mockups/build.py` and re-shoot the scenes.
- [x] T024 Run `scripts/build.sh` (build + smoke test) and the headless `tests/Nota.ModularUiTest` run; fix any regressions.
- [ ] T025 Run the `nota-docs` and `nota-features` skills: sync the user docs (EN + RU) and `FEATURES.md` with the new Mixer Devices section (this is a user-visible feature with a CHANGELOG entry).

---

## Dependencies & Execution Order

### Phase Dependencies

- **Phase 1 (Setup)** — no dependencies.
- **Phase 2 (Foundational)** — depends on Phase 1. **Blocks all user stories** (model,
  event wiring, `FitHeight` state, sync).
- **Phase 3 (US1)** — depends on Phase 2. MVP.
- **Phase 4 (US2)** — depends on US1 (section shell exists).
- **Phase 5 (US3)** — depends on US1 (section shell + `_devicesSections`).
- **Phase 6 (US4)** — depends on US1 (rows exist) and T005 (event wiring).
- **Phase 7 (US5)** — depends on Phase 2 (model) and T003 (`DevicesH` compact value);
  independent of US1–US4 except for shared `StripDeviceRow` code.
- **Phase 8 (Polish)** — depends on all user stories.

### User Story Dependencies

- US1: none beyond Phase 2.
- US2: US1.
- US3: US1.
- US4: US1 (+ T005).
- US5: Phase 2 only.

### Within Each Story

- Model/section first, then interaction, then tests for that story.
- Tests for a story can be written as its UI lands (headless harness needs the real
  `MainWindow`); they are not a separate TDD gate.

### Parallel Opportunities

- T001 and T002 are independent of everything (different files).
- T020–T022 (US5) can run in parallel with US2–US4 once Phase 2 lands.
- T023 (mockup) can run in parallel with any implementation phase.

## Implementation Strategy

**MVP first**: Phases 1–3 deliver the core A/B-from-the-strip value (rows, switches,
sync). Verify with the quickstart § Manual validation items 1–2, then continue
incrementally: US2 (scroll) → US3 (hide) → US4 (open) → US5 (compact) → polish.

**Incremental delivery**: each phase is independently testable via the headless checks
added in that phase; the Mixer remains fully usable after every phase.
