<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Implementation Plan: Automation you can find and get back to

**Branch**: `feat/138-automation-discoverability` | **Date**: 2026-12-17 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/138-automation-discoverability/spec.md`
(issues #144, #264 part 2, #456, #253)

## Summary

Make parameter automation reachable from where the user already is, and make a hand override
visible and undoable one lane at a time.

- **Control → lane.** One window-level right-click handler finds the control's MIDI Learn
  binding (as the Controller submenu does), maps it to an automation address, and adds
  Show / Re-enable / Delete automation and Reset to default. No per-card code.
- **Touch → lane.** Already there (`WriteStarted` → `OnAutomationWriteStarted`); extend it to
  rack targets and fix custom-drawn editors that never begin a write.
- **Per-track automation.** `ShowsAutomation` per track replaces the global flag at every
  per-row check; the global toggle becomes "all". A header glyph shows that a track has
  automation and toggles it. Saved with the project.
- **Overrides.** The engine already keeps a per-lane override list; expose it (count, item,
  re-enable one) through the C ABI, fix lane removal leaving stale entries, and drive markers
  on controls and lanes from it. The Re-enable chip gets its own never-collapsed toolbar
  slot and the accent style.

## Nota: Read Before Planning

- **Engine** → [`ARCHITECTURE.md`](../../ARCHITECTURE.md): the addition is control-thread only
  (no AR-4/AR-6 impact); `Automation.h` stays < 180 lines; `EngineAutomationWrite.cpp`
  (641 lines) stays < 1,000; `clang-format -i` on every touched native file.
- **UI** → [`DESIGN.md`](../../DESIGN.md) and the `nota-design` skill for the marker and chip
  tokens.
- **Managed engine interop** → imports only in `Nota.Engine/Interop`; app features get
  `AutomationController` / `AutomationLanes`, never handles.

## Technical Context

**Language/Version**: C++20 (engine: three C functions, one bug fix); C# / .NET 10 (app,
engine library, MCP).

**Primary Dependencies**: Avalonia (existing). No new dependency.

**Storage**: project file — optional `automationView` per track / return / master; format
version + 1.

**Audio-Thread Impact**: none new. Per-lane re-enable clears the same `suppressRead` flag the
all-lanes path clears today, from the control thread; the override list is never read by the
audio thread.

**Testing**: smoke test (`tests/Nota.SmokeTest`) for the C ABI and lane-removal fix; extended
`nota_engine_automation_write_selftest`; managed unit tests for `MidiTarget →
AutomationAddress`, project round-trip of `automationView`, and a coverage test that every
automatable parameter of every built-in device card has a bound control.

**Target Platform**: macOS, Windows, Linux desktop.

**Project Type**: desktop app (native engine + Avalonia).

**Performance Goals**: no visual-tree walks on the UI tick; markers update within one UI tick
of an override; right-click menu opens instantly.

**Constraints**: one lane per track (Clarifications Q1); no auto re-enable on playback
(Q2); plug-in GUIs out of reach.

**Scale/Scope**: ~45 binding sites, ~8 shared control classes, ~15 `_automationMode` checks.

## Constitution Check

| Principle | Status |
|-----------|--------|
| 0 Issue first | #144, #264, #456, #253, all in milestone 0.63.2; PR references all four |
| I Real-time safety | Pass — control-thread only (see Audio-Thread Impact) |
| II Boundary | Pass — three new `nota_*` functions in `nota_engine.h`; imports in `Nota.Engine/Interop` |
| III Licensing | Pass — no dependency; SPDX headers on new files |
| IV Verification | Smoke test extended for the engine behaviour change |
| V One logical change | One change: "automation discoverability". Four issues share one mapping (control → lane) and one state (override list); split by user story in commits. See Complexity Tracking |
| VI Docs | CHANGELOG, FEATURES.md (`nota-features`), automation page EN + RU (`nota-docs`), no new shortcut (`nota-shortcuts` not needed unless the header toggle gets one) |
| VII Spec first | This spec |
| IX Native gates | Header size, monolith limits, strict warnings, `clang-format` |

Post-design re-check: unchanged, pass.

## Project Structure

### Documentation (this feature)

```text
specs/138-automation-discoverability/
├── spec.md
├── plan.md            # this file
├── research.md        # R1–R9
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── c-abi.md
│   └── ui.md
└── tasks.md           # /speckit-tasks
```

### Source Code (touched)

```text
src/native/nota.engine/
├── modules/c_abi/include/nota/nota_engine.h          # 3 functions (contracts/c-abi.md)
├── modules/c_abi/src/nota_engine_automation.cpp      # their bodies
├── modules/engine/include/nota/engine/Automation.h   # overrideCount / overrideAt / reenableLane
├── modules/engine/src/api/ClipAndAutomationApi.cpp
└── modules/engine/src/automation/
    ├── AutomationOps.h
    └── EngineAutomationWrite.cpp                     # reenableLane; removeAutomationLane fix; self-test

src/managed/
├── Nota.Engine/
│   ├── Interop/NativeMethods.Automation.cs           # imports
│   └── AutomationLanes.cs                            # Overrides, IsOverridden, Reenable
├── Nota.Infrastructure/Persistence/
│   ├── ProjectModel.cs                               # AutomationViewDto on TrackDto / returns / master
│   └── ProjectService.cs                              # format version + 1, load/save
├── Nota.App/
│   ├── Automation/AutomationAddress.cs               # new: MidiTarget → address, lane match
│   ├── Automation/AutomationContextMenu.cs           # new: window-level menu items (US1, US4)
│   ├── Automation/AutomationMarkers.cs               # new: state service → attached AutomationState
│   ├── Controls/{Knob,PanKnob,SliderTrack,VFader,MeterFader,MiniFader,ToggleSwitch,SwitchTrack}.cs
│   │                                                 # draw marker; IResettableControl
│   ├── Controllers/ControllerContextMenu.cs          # share the "find bound control" walk
│   ├── ArrangementView.cs / .Automation.cs / .AutoEditor.cs / .LaneControl.cs / .Controls.cs
│   │                                                 # ShowsAutomation per row; header glyph; dimmed lane; pill menu
│   ├── ArrangementView.Vms.cs                        # TrackVM.ShowsAutomation
│   ├── MainWindow.axaml(.cs) / MainWindow.TransportOverflow.cs
│   │                                                 # chip as its own part; global toggle = all
│   └── DeviceCards/**                                # add missing bindings / BeginWrite (coverage test)
├── Nota.Mcp/Tools/AutomationTools.cs                 # overridden flag; reenable_automation
├── Nota.Application/Localization/en.json             # new strings

tests/
├── Nota.SmokeTest/                                   # per-lane override, re-enable one, remove lane
└── Nota.UnitTests/                                     # address mapping, persistence, coverage
```

**Structure Decision**: new app code goes in a small `Nota.App/Automation/` folder (address,
menu, markers) so the Arrangement partials don't grow further; everything else edits existing
files.

## Delivery order

Commits follow the user stories so each can be reviewed and tested alone:

1. **Engine + interop** (blocks US4): C ABI, removal fix, self-test, smoke test, managed API.
2. **AutomationAddress** (blocks US1, US2, US4): mapping + unit tests + binding coverage test.
3. **US1** control menu: Show / Delete / Reset (+ Re-enable once 1 is in).
4. **US4** markers, dimmed lane, chip slot and style, lane-pill items, MCP.
5. **US3** per-track show state, header glyph, global toggle as "all", persistence.
6. **US2** rack targets in `OnAutomationWriteStarted`, missing `BeginWrite` in custom editors.
7. Docs: CHANGELOG, FEATURES.md, nota-docs automation page (EN + RU), screenshots.

## Risks

- **Per-row automation check** touches pointer routing in the lanes: a missed site means a
  click edits clips on a track that shows automation, or the reverse. Mitigation: replace
  `_automationMode` reads with one helper and grep for leftovers; quickstart scenario 4.
- **Binding gaps** on custom cards would leave controls without the menu. The coverage test
  makes gaps visible; fixing them is in scope.
- **Marker noise**: dots on many knobs could clutter cards. Draw only for Automated /
  Overridden (not for "automatable"), and keep the dot small; review with `nota-design`.

## Complexity Tracking

| Violation | Why Needed | Simpler Alternative Rejected Because |
|-----------|------------|-------------------------------------|
| Four issues in one PR (principle V) | They share the control → lane mapping and the override list; the user asked for them as one batch | Four PRs would land the same mapping and markers piecemeal and re-touch the same files; commits stay split by story for review |
