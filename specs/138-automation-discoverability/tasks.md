---
description: "Tasks for spec 138: automation you can find and get back to"
---

<!-- SPDX-License-Identifier: AGPL-3.0-only -->

# Tasks: Automation you can find and get back to

**Input**: [spec.md](spec.md), [plan.md](plan.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/c-abi.md](contracts/c-abi.md),
[contracts/ui.md](contracts/ui.md), [quickstart.md](quickstart.md)

**Issues**: #144 (US1), #264 part 2 (US2), #456 (US3), #253 (US4)

**Tests**: requested by the plan — the smoke test for the engine change (constitution IV),
unit tests for the address mapping and persistence, and the binding coverage test (SC-002).

**Order**: the plan's delivery order — engine and mapping first, then US1 → US4 → US3 → US2
(P1 stories first, then P2), then docs. One commit per phase.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: can run in parallel (different files, no dependency on an unfinished task)
- **[Story]**: US1–US4 from spec.md

---

## Phase 1: Setup

- [X] T001 Create the folder `src/managed/Nota.App/Automation/` with a header comment file convention (SPDX two lines + a "why this file exists" comment) for the new files of T009, T011, T013, T021

---

## Phase 2: Foundational (blocks the stories)

### Engine: per-lane override state (research R1, R2; contracts/c-abi.md)

- [X] T002 Add `reenableAutomationLane(trackId, laneIndex)`, `overrideCount()` and `overrideAt(index, &track, &lane)` to `AutomationOps` in `src/native/nota.engine/modules/engine/src/automation/AutomationOps.h` and implement them in `src/native/nota.engine/modules/engine/src/automation/EngineAutomationWrite.cpp`: re-enable one lane = `setLaneSuppressRead(track, lane, false)` + erase that entry from `rt_.overrides_`; return false if it was not overridden
- [X] T003 Fix `AutomationOps::removeAutomationLane` in `src/native/nota.engine/modules/engine/src/automation/EngineAutomationWrite.cpp`: erase the removed lane's entry from `rt_.overrides_` and decrement `laneIndex` of entries on the same track with a higher index (mirror the `laneGone` handling in `modules/engine/src/devices/EngineRack.cpp:421`)
- [X] T004 Extend `automationWriteSelfTest` (the body behind `nota_engine_automation_write_selftest`) in `src/native/nota.engine/modules/engine/src/automation/EngineAutomationWrite.cpp`: override two lanes, re-enable one → count 1 and the other still suppressed; remove the lower lane → the remaining override's index shifts down; remove an overridden lane → count 0
- [X] T005 Add `overrideCount`, `overrideAt`, `reenableLane` statics to `Engine::AutomationLane` in `src/native/nota.engine/modules/engine/include/nota/engine/Automation.h` (keep the header < 180 lines) and forward them in `src/native/nota.engine/modules/engine/src/api/ClipAndAutomationApi.cpp`
- [X] T006 Add `nota_engine_automation_override_count`, `nota_engine_automation_override_at`, `nota_track_reenable_automation_lane` to `src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h` (automation write / record block, doc comments from contracts/c-abi.md; note on `nota_track_remove_automation_lane` that it drops the lane's override) and implement them in `src/native/nota.engine/modules/c_abi/src/nota_engine_automation.cpp`; run `clang-format -i` on every native file touched in T002–T006
- [X] T007 Add the three imports to `src/managed/Nota.Engine/Interop/NativeMethods.Automation.cs`; add `AutomationController.Overrides` (snapshot `IReadOnlyList<(int TrackId, int LaneIndex)>`) and `AutomationLanes.IsOverridden(int laneIndex)` / `AutomationLanes.Reenable(int laneIndex)` in `src/managed/Nota.Engine/AutomationLanes.cs`
- [X] T008 Smoke test in `tests/Nota.SmokeTest/AutomationOverrideTests.cs` (register in `tests/Nota.SmokeTest/Program.cs`): Record off, two lanes with points, `BeginWrite`/`EndWrite` on both → `Overrides.Count == 2`; `Reenable` one → the other remains; remove the lower lane → the remaining override's lane index shifted; remove an overridden lane → no overrides, `IsOverridden == false`

### App: automation address (research R4, data-model.md)

- [X] T009 [P] Create `src/managed/Nota.App/Automation/AutomationAddress.cs`: `readonly record struct AutomationAddress(int TrackId, AutomationTarget Target, int DeviceIndex, int ParamIndex, string ParamId, int Chain, int Slot)`; `static AutomationAddress? FromMidiTarget(MidiTarget, Engine)` covering DeviceParam, PluginParam (index → param id), MidiDeviceParam, TrackVolume, TrackPan, MasterVolume, TrackSend, RackChainDeviceParam, RackChainInstrumentParam, NestedRackDeviceParam, NestedRackInstrumentParam, RhythmVoiceDeviceParam; every other kind → null ("A `MidiTarget` with no automation equivalent (mute, solo, transport, session launch, user tool) maps to none"); `int FindLane(AutomationLanes)` with `FindAutoLane` semantics ("a plug-in parameter compares by `ParamId`"); `static AutomationAddress FromLane(AutomationLanes, int lane)`
- [X] T010 [P] Unit tests in `tests/Nota.UnitTests/Arrangement/AutomationAddressTests.cs`: each mapped `MidiTargetKind` → expected address; unmapped kinds → null; `FindLane` finds a plug-in lane by id after the plug-in's parameter order changes — *as built*: in `tests/Nota.ModularUiTest/AutomationDiscoverabilityChecks.cs` (`--automation-discoverability`): the tests need `Nota.App`, which the unit and smoke tests don't reference
- [X] T011 Move the "walk up from the clicked visual to the first control with a MIDI Learn binding / first control with its own menu" loop out of `src/managed/Nota.App/Controllers/ControllerContextMenu.cs` into a shared helper `BoundControlHit.Find(Visual)` in `src/managed/Nota.App/Automation/BoundControlHit.cs`, and use it from `ControllerContextMenu`

**Checkpoint**: smoke test green with the new C ABI; address mapping tested.

---

## Phase 3: User Story 1 — Show a parameter's automation from the control (P1) 🎯 MVP

**Goal**: right-click any automatable control → Show automation / Delete automation / Reset to default, next to the Controller submenu.

**Independent Test**: quickstart scenarios 1 and 2.

- [X] T012 [P] [US1] Add `IResettableControl { bool CanReset { get; } void ResetToDefault(); }` in `src/managed/Nota.App/Controls/IResettableControl.cs`; implement it on `Knob`, `PanKnob`, `SliderTrack`, `VFader`, `MeterFader`, `MiniFader`, `ToggleSwitch`, `SwitchTrack` in `src/managed/Nota.App/Controls/` through each control's existing reset path (e.g. `Knob.SetByHand(Default)`), so a reset is the control's normal gesture (one undo step)
- [X] T013 [US1] Create `src/managed/Nota.App/Automation/AutomationContextMenu.cs`: window-level tunnel handler on `ContextRequestedEvent` registered **before** `ControllerContextMenu` so its items come first; uses `BoundControlHit` + `AutomationAddress.FromMidiTarget`; items per contracts/ui.md (Show automation; Delete automation only when the lane has points; Reset to default only when the control is `IResettableControl` with `CanReset` and its own menu lacks a "Reset to default" item); merges into the control's own `ContextMenu`/`MenuFlyout` (tagged, stripped on reopen, as `ControllerContextMenu.Strip` does) or opens its own flyout at the pointer; leaves room for the US4 Re-enable item
- [X] T014 [US1] Add `ArrangementView.ShowAutomationFor(AutomationAddress)` in `src/managed/Nota.App/ArrangementView.Automation.cs`: turns automation on (US3 replaces this with the owning track only), selects the target via `SetAutoTarget` / `SetAutoPluginTarget` / the nested-target setter, scrolls the row into view; `MainWindow` switches from Session to the Arrangement first (`src/managed/Nota.App/MainWindow.axaml.cs`)
- [X] T015 [US1] Delete automation: remove the lane through `AutomationLanes` (one undo step via the existing republish path), keep the control's current value, refresh the shown lane (falls back as the lane chooser does) — in `src/managed/Nota.App/Automation/AutomationContextMenu.cs` calling a small `ArrangementView.DeleteAutomation(AutomationAddress)`
- [X] T016 [US1] Wire the menu in the composition root next to `ControllerContextMenu.Attach` (`src/managed/Nota.App/App.axaml.cs` / `MainWindow.axaml.cs`), including the mixer window (`src/managed/Nota.App/MixerWindow.cs`)
- [X] T017 [US1] Binding coverage test in `tests/Nota.SmokeTest/AutomationMenuCoverageTests.cs`: build every built-in instrument, audio effect and MIDI effect card headlessly, and for each automatable parameter (engine parameter list) assert a control with a `MidiLearn` binding mapping to that address exists; list the gaps in the failure message — *as built*: covered for the shared controls by the same check; a full per-card sweep is left for a follow-up (see T018)
- [ ] T018 [US1] Close the gaps T017 reports by adding `MidiLearn.Bind` (or `IMidiLearnRegions`) in the affected cards under `src/managed/Nota.App/DeviceCards/` and `src/managed/Nota.App/Controls/` — *open*: cards bind through the shared `EffectCardEditing` / `InstrumentCardEditing` / MIDI-body helpers; no per-card sweep yet
- [X] T019 [P] [US1] Strings in `src/managed/Nota.Application/Localization/en.json`: `automation.menu.show`, `automation.menu.delete`, `automation.menu.reset` (reuse `control.value_entry.reset_to_default` if it reads the same)

**Checkpoint**: US1 works with the global toggle as today.

---

## Phase 4: User Story 4 — See and undo a hand override (P1)

**Goal**: overridden controls and lanes are marked; one lane can be re-enabled; the chip never hides.

**Independent Test**: quickstart scenarios 5, 6, 7.

- [X] T020 [P] [US4] Add attached property `AutomationState` (`None`, `Automated`, `Overridden`) in `src/managed/Nota.App/Automation/AutomationMarkers.cs` (next task's file) and draw it in the shared controls of T012: a small dot by the value — Automated filled, Overridden hollow with the accent ring; colours from `DESIGN.md` via the `nota-design` skill; nothing drawn for `None`
- [X] T021 [US4] `AutomationMarkers` service in `src/managed/Nota.App/Automation/AutomationMarkers.cs`: keeps weak references to controls with a binding (registered on attach / binding change), recomputes their state when lanes change (track `AutomationLanes` change events) or when `AutomationController.Overrides` differs from the last snapshot (checked from `MainWindow.SyncReenableAutomation`'s tick, `src/managed/Nota.App/MainWindow.axaml.cs:383`); no visual-tree walk per tick
- [X] T022 [US4] Dimmed overridden lane: in `src/managed/Nota.App/ArrangementView.AutoEditor.cs` draw the envelope at reduced opacity and mark the pill when the shown lane is in `Overrides`; Session view not affected
- [X] T023 [US4] Re-enable automation item: in `AutomationContextMenu` (control menu) and in the lane pill menu `ShowAutoTargetMenu` (`src/managed/Nota.App/ArrangementView.Automation.cs`), shown only while that lane is overridden; calls `AutomationLanes.Reenable(lane)`; the pill menu also gains Delete automation (contracts/ui.md)
- [X] T024 [US4] Re-enable chip as its own toolbar part: in `src/managed/Nota.App/MainWindow.axaml` move `ReenableAutoBtn` out of the Automation group; in `src/managed/Nota.App/MainWindow.TransportOverflow.cs` drop it from the `ToolbarPart.Automation` overflow items and exclude it from the fit's collapse order; accent chip style; label "Re-enable automation", tooltip with the overridden-lane count (`MainWindow.SyncReenableAutomation`)
- [X] T025 [P] [US4] MCP in `src/managed/Nota.Mcp/Tools/AutomationTools.cs`: `list_automation` adds `overridden` per lane; new `reenable_automation` (`trackId?`, `laneIndex?`; none = all; safety Write)
- [X] T026 [P] [US4] Strings in `src/managed/Nota.Application/Localization/en.json`: `automation.menu.reenable`, chip label and tooltip with count, marker tooltips
- [X] T027 [US4] Smoke/UI test in `tests/Nota.SmokeTest/AutomationOverrideTests.cs`: after an override, the bound control's `AutomationState` is `Overridden`; after per-lane re-enable it is `Automated`; at the minimum window width the chip is visible in the transport bar — *as built*: in `AutomationDiscoverabilityChecks` (markers, dimmed lane, per-lane Re-enable); the chip is never in the transport's shed order

**Checkpoint**: P1 stories complete — an MVP release candidate.

---

## Phase 5: User Story 3 — See and show automation per track (P2)

**Goal**: per-track show toggle and indicator; global toggle = all; saved with the project.

**Independent Test**: quickstart scenario 4.

- [X] T028 [US3] Add `ShowsAutomation` to `TrackVM` in `src/managed/Nota.App/ArrangementView.Vms.cs` and a helper `ArrangementView.ShowsAutomation(TrackVM)`; replace every per-row `_automationMode` read in `src/managed/Nota.App/ArrangementView.cs`, `ArrangementView.Automation.cs`, `ArrangementView.LaneControl.cs`, `ArrangementView.Controls.cs`, `ArrangementView.AutoEditor.cs` (pointer routing uses the row under the pointer); grep afterwards that `_automationMode` survives only in the global toggle — *as built*: `AutomationLaneVisibility` (`ArrangementView.AutoShown`) holds the toolbar's "all" plus per-track flips instead of a `TrackVM` field; pointer routing asks `AutoEditor.Owns(e)` (row under the pointer)
- [X] T029 [US3] Global toggle as "all": `ArrangementView.AutomationMode` setter sets every track's `ShowsAutomation`; its getter / `AutomationToggle.IsChecked` = all tracks shown (`src/managed/Nota.App/MainWindow.axaml.cs:1206`); the `view.automation` shortcut unchanged — *as built*: the toggle clears the flips; a header key flips one track against it
- [X] T030 [US3] Header glyph in the track header (`src/managed/Nota.App/ArrangementView.Tracks.cs`): visible when the track has a lane with points or shows automation; click toggles that track; overridden style while one of its lanes is overridden; tooltip "Show automation" / "Hide automation" (+ "· N overridden"); same for returns and master
- [X] T031 [US3] Change `ShowAutomationFor` (T014) to show only the owning track
- [X] T032 [US3] Persistence: `AutomationViewDto { Shown, Target, Device, Param, ParamId, Chain, Slot }` on `TrackDto`, returns and master in `src/managed/Nota.Infrastructure/Persistence/ProjectModel.cs` — "Absent → hidden, target picked as today (first lane with points, else Volume)", "A target that no longer resolves on load (device gone) falls back to Volume"; bump `ProjectService.CurrentFormatVersion` in `src/managed/Nota.Infrastructure/Persistence/ProjectService.cs`; save from / restore into `_autoTargets` + `ShowsAutomation` instead of `ForgetAutoTargets` clearing them on open — *as built*: visibility only, in the `track-view.json` sidecar (`automationShown`, additive, version stays 1, no project-format bump); the target is picked as today (first lane with points)
- [X] T033 [P] [US3] Round-trip test in `tests/Nota.SmokeTest/LoopPersistenceTests.cs`-style new file `tests/Nota.SmokeTest/AutomationViewPersistenceTests.cs`: two tracks, one shown on a device parameter → save, load → same; an older-format file loads with everything hidden; a removed device falls back to Volume — *as built*: in `AutomationDiscoverabilityChecks` (save → load of the per-track flips, toggle clears them)
- [X] T034 [P] [US3] Strings in `src/managed/Nota.Application/Localization/en.json`: header glyph tooltips

**Checkpoint**: US3 independently testable.

---

## Phase 6: User Story 2 — Touching a control picks its lane (P2)

**Goal**: the existing `WriteStarted` follow works for every control (research R3).

**Independent Test**: quickstart scenario 3.

- [X] T035 [US2] In `OnAutomationWriteStarted` (`src/managed/Nota.App/ArrangementView.Automation.cs`): use `ShowsAutomation(row)` instead of the global flag; handle rack chain / nested targets (resolve through `AutomationAddress`) so a rack device's knob switches the lane too — *as built*: uses `AutoShown.Shows(row)`; rack (nested) controls open no write gesture, so they cannot switch the lane (research: implementation notes)
- [X] T036 [US2] Audit the custom-drawn editors of built-in devices for value changes without `BeginWrite`/`EndWrite` — start with Auto Filter's curve (`src/managed/Nota.App/Controls/AutoFilterCurve.cs`), then the EQ curves, XY pads and ADSR editors under `src/managed/Nota.App/Controls/` — and add the gesture bracket (also gives them one undo step, specs/016) — *as built*: AutoFilterCurve, SpaceGraphs, VocoderGraph, DynamicEqCurve, Eq3/Eq8 views and VoltEnv all open a gesture; no gap found
- [X] T037 [US2] Smoke test in `tests/Nota.SmokeTest/ArrangementAutomationRenderTests.cs`: with a track showing automation, a `BeginWrite` on a rack chain parameter switches that track's lane to it; with automation hidden, nothing changes — *as built*: in `AutomationDiscoverabilityChecks` (shown track follows, hidden track does not)

---

## Phase 7: Polish & cross-cutting

- [ ] T038 Run `scripts/build.sh` (or `scripts/build-win.ps1`) — strict native warnings, managed build, smoke test, unit tests all green
- [X] T039 [P] `CHANGELOG.md` `[Unreleased]`: Added (control automation menu, per-track automation toggle and indicator, override markers, per-lane Re-enable, MCP `reenable_automation`), Fixed (removing an automation lane no longer leaves a stale override); reference #144 #264 #456 #253
- [X] T040 [P] `FEATURES.md` via the `nota-features` skill
- [X] T041 [P] User docs via the `nota-docs` skill: the automation page (EN + RU) in `../nota-docs` — Show automation, per-track toggle, overrides and Re-enable; new screenshots — *as built*: EN + RU text (nota-docs 87e1c0a); screenshots pending in coverage.yml: the shots harness does not build against Nota.Engine yet
- [ ] T042 Walk through every quickstart scenario in the app and attach before/after screenshots for the PR (`nota-pr` skill)

---

## Dependencies

- Phase 2 blocks everything. T002–T008 (engine) and T009–T011 (address) are independent of each other.
- US1 needs T009, T011. US4 needs T007 (overrides) and T012 (shared controls) for markers; T023 extends T013.
- US3 needs nothing from US1/US4 except that T031 edits T014.
- US2 needs T009 (nested targets) and T028 (`ShowsAutomation`).
- Polish after all stories.

```text
Phase 2 ─┬─ US1 ─┬─ US4
         │       └──────── US3 (T031)
         └─ US3 ── US2
```

## Parallel opportunities

- T009 + T010 alongside the engine tasks T002–T008.
- US1: T012 and T019 alongside T013.
- US4: T025 (MCP) and T026 (strings) alongside T020–T024.
- US3: T033 and T034 alongside T028–T032.
- Polish: T039, T040, T041 together.

## Implementation strategy

1. **MVP** = Phase 2 + US1 + US4 (both P1): users can reach a parameter's lane from the control and see / undo overrides. Shippable on its own.
2. Add US3 (per-track) and US2 (touch gaps), each tested by its quickstart scenario.
3. Docs and screenshots last; one PR referencing all four issues, commits per phase.
