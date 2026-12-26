<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->
# Implementation Plan: MIDI Map tab redesign

**Branch**: `feat/1495-midi-map-redesign` | **Date**: 2026-12-26 | **Spec**: [spec.md](spec.md)

**Input**: [`spec.md`](spec.md), [`mockup.html`](mockup.html), issue
[nota-daw/nota#1495](https://github.com/nota-daw/nota/issues/1495)

## Summary

Replace the flat list of cards with groups by target. One class reads the mappings and the tracks
and returns what to show; the view compares that with what it shows and touches only the rows that
changed, so a drag, the scroll position and a value being typed survive changes from elsewhere. Each
row lays itself out for three widths. The two-ended bar already used by Nota Velocity gets a shell
look. Reasons and rejected options are in [`research.md`](research.md).

## Technical Context

**Language/Version**: C# / .NET 10

**Primary Dependencies**: Avalonia, already used. No new dependency.

**Storage**: none new; mappings are saved as before

**Audio-Thread Impact**: none, UI only

**Testing**: `Nota.ModularUiTest --midi-map` (new, Avalonia headless with a real engine),
`Nota.SmokeTest` (design rules, mapping save and load), `Nota.ArchitectureTests`

**Target Platform**: Windows, macOS, Linux

**Project Type**: desktop app

**Performance Goals**: names are compared four times a second, only while the tab is visible; no
layout work when nothing changed

**Constraints**: 120–304 px of tab width at browser widths 160–344; the engine is not read while a
freeze or export has it suspended

**Scale/Scope**: one browser tab; around 30 mappings is typical, hundreds are possible

No open questions.

## Constitution Check

| Principle | Before | After design |
|---|---|---|
| 0. Issue first | #1495 is open | Same |
| I. Audio safety | Pass: UI only | Pass |
| II. Boundary | Pass: no C ABI change | Pass: the view gets `TrackCollection` and the learn service, not `Engine` |
| III. Licensing | Pass | Pass: no dependency; SPDX headers on new files |
| IV. Verification | Pass | New UI checks run in the build scripts |
| V. One change per PR | Pass | Pass: one tab, one pull request |
| VI. Documentation | Pass | CHANGELOG, `FEATURES.md`, `DESIGN.md`, user docs |
| VII. Mockup and spec first | Pass | Mockup agreed on 2026-12-26 |
| VIII. Safety not weakened | Pass | Pass |
| IX. Native gates | Not touched | Not touched |

No violations to justify.

## Project Structure

```text
src/managed/
├── Nota.App/
│   ├── MidiMap/
│   │   ├── MidiMapContents.cs   # new: mappings + tracks -> groups and row texts
│   │   ├── MidiMapView.cs       # moved and rewritten: header, list, footer, empty state, refresh
│   │   ├── MidiMapGroupView.cs  # new: heading that stays in view, and its rows
│   │   ├── MidiMapRow.cs        # new: one mapping, laid out for three widths
│   │   └── PercentValue.cs      # new: a percentage that is dragged or typed
│   ├── Controls/RangeSliderTrack.cs   # a Shell look with direction
│   ├── BrowserView.cs, MainWindow.axaml.cs   # pass tracks and the suspended check
│   ├── MidiLearn.cs, MidiLearnService.cs, Mcp/McpAppServices.cs   # a source names itself once: alone and in full
└── Nota.Application/Localization/en.json

tests/Nota.ModularUiTest/MidiMapChecks.cs     # new, --midi-map
scripts/build-win.ps1, build-linux.sh, build.macos.sh
```

**Structure Decision**: the texts and groups are separate from the controls so they can be checked
without laying anything out. They stay in `Nota.App` because mappings, glyphs and track names do.

## Where each requirement is met

| Requirements | Where | Checked by |
|---|---|---|
| FR-001 – FR-004 | `MidiMapContents` | `--midi-map` |
| FR-005, FR-013 | `MidiMapView` refresh | `--midi-map` |
| FR-006, FR-016 | `MidiMapView` | `--midi-map`, screenshots |
| FR-007 – FR-010 | `MidiMapRow`, `RangeSliderTrack`, `PercentValue` | `--midi-map` |
| FR-011, FR-012 | `MidiMapRow` | `--midi-map` |
| FR-014, FR-018 | `MidiMapRow` layout | `--midi-map` at three widths and the largest Text size |
| FR-015, FR-017 | Tokens, `Loc` keys | Smoke test design rules, screenshots in four themes |
| FR-019 | Nothing changed outside the tab | Existing smoke test |

## Risks

| Risk | What we do |
|---|---|
| Changing `RangeSliderTrack` alters Nota Velocity | The device look stays the default; its existing checks run |
| Reading track names during freeze or export | Same guard as the track inspector |
| Refreshing during a drag drops the pointer | The refresh waits for the drag to end |
