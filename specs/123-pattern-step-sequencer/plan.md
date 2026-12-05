# Implementation Plan: Pattern step sequencer for every MIDI track

**Branch**: `feat/665-pattern-grid` | **Date**: 2026-12-05 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/123-pattern-step-sequencer/spec.md` ([approved issue #665](https://github.com/nota-daw/nota/issues/665))

## Summary

The Pattern tab stops being a Drum Rack feature and becomes a step sequencer for any MIDI clip. Rows are Drum Rack pads when there is a rack. Otherwise they are user rows with a pitch and a name, kept per track. Each row has its own straight or triplet resolution, placed by time, so all rows share one width. The resolution is detected from the notes when nothing fits the remembered one. Velocity becomes the fill height inside every lit step, and the velocity lane goes away. Shift-drag shapes velocity.

The grid is redrawn as one custom-drawn control. It owns pointer capture, which also makes drag-to-paint work. Pure logic (step math, detection, rows, note edits, sidecar) moves to `Nota.Presentation/Pattern/` and is covered by the smoke test. Row metadata is stored in a bundle sidecar, so there is no engine or C ABI change.

## Nota: Read Before Planning

- **UI work** → [`DESIGN.md`](../../DESIGN.md) and the `nota-design` skill. The approved look is [`mockup.html`](mockup.html), and the gestures are in [`contracts/pattern-ui.md`](contracts/pattern-ui.md).
- **Shortcuts / gestures** → the `nota-shortcuts` skill (new Shift-drag velocity and Ctrl/⌘-wheel gestures go into `ShortcutLayout`).
- **Docs** → `nota-features` (FEATURES.md "Pattern (step sequencer)") and `nota-docs` (EN and RU pages, screenshots).

## Technical Context

**Language/Version**: C# / .NET 10, Avalonia 12. No C++.

**Primary Dependencies**: none new.

**Storage**: bundle sidecar `pattern-rows.json` (keyed by track index, versioned, see [data-model.md](data-model.md)), and `Settings.PatternRowHeight` for the row height.

**Audio-Thread Impact**: None. Notes are written through the existing `SetClipNotes` / `SetClipNotesLive` / `SetSessionNotes`, which already respect AR-4 and AR-5. Auditioning uses the existing `TrackNoteOn` / `TrackNoteOff`.

**Testing**: `tests/Nota.SmokeTest` with a new `PatternGridTests.cs` (pure `Nota.Presentation` logic). The existing `DesignTokenCheck` runs (Studio, Themes, Labels, Icons, Localization) cover the new view files. Manual runs follow [quickstart.md](quickstart.md).

**Target Platform**: Windows, macOS, Linux desktop.

**Project Type**: desktop app (managed UI layer).

**Performance Goals**: 16 rows × 64 steps edit and play at the display rate, and painting shows no lag (SC-008). The lane redraws only on note, velocity or playhead change, never as a per-cell visual tree.

**Constraints**: the grid stays the clip, with no shadow copy of notes. Notes off the rows' pitches and off-grid notes are never changed by view operations (SC-006).

**Scale/Scope**: about 8 new or replaced managed files, 3 edited host files, `en.json` keys, tests, and the CHANGELOG, FEATURES and docs updates.

## Constitution Check

| Principle | Status |
|---|---|
| 0 Approved issue | #665 carries `approved`. Scope: the issue's three parts (row source, per-row resolution, in-step velocity). Drag-to-paint is part of the new grid (research R4) |
| I Real-time safety | No audio-thread code |
| II Boundary discipline | No ABI change. View metadata stays managed-side |
| III Licensing | New files carry the SPDX header. No dependency |
| IV Verification | Smoke test extended (`PatternGridTests`). `scripts/build-win.ps1` must be green |
| V One logical change | One PR: the Pattern tab redesign for #665 |
| VI Docs in sync | CHANGELOG `[Unreleased]`, FEATURES.md, user docs, Shortcuts screen |
| VII Spec-first | spec, plan and tasks before code |
| VIII / IX | Not touched (no native code) |

Post-design re-check: still passes. The sidecar choice (R1) is what keeps II clean.

## Project Structure

### Documentation (this feature)

```text
specs/123-pattern-step-sequencer/
├── spec.md · plan.md · research.md · data-model.md · quickstart.md
├── contracts/pattern-ui.md
├── mockup.html · mockup-dark.png · mockup-light-plugin.png
├── checklists/requirements.md
└── tasks.md            # /speckit-tasks
```

### Source Code

```text
src/managed/Nota.Presentation/Pattern/          # new, pure, tested
├── StepResolution.cs        # the 8 resolutions, step math, OnGrid
├── ResolutionDetector.cs    # coarsest-fit detection (R3)
├── PatternRow.cs            # row value + RowBuilder (rack / saved / seeded / GM)
├── PatternNoteEdits.cs      # toggle, paint, velocity, accent, repitch, remove, clear, unmapped
└── PatternRowStore.cs       # per-track state, resolution choice (R2), sidecar DTO + save/load

src/managed/Nota.App/Pattern/                   # replaces DrumPatternView.cs
├── PatternView.cs           # shell: header, ruler, rows host, Reload / SetPlayhead, Changed
├── PatternView.Header.cs    # All rows, row height, Clear, pages, "N notes on other pitches · Add rows"
├── PatternRowHeader.cs      # name / pitch / steps / resolution chip, audition, rename, context menu
└── PatternLane.cs           # custom-drawn steps for all rows; capture-owned paint / velocity / wheel

src/managed/Nota.App/MainWindow.Detail.cs       # tab gate (R7), BuildPatternView → PatternView
src/managed/Nota.App/MainWindow.Files.cs        # save / load pattern-rows.json
src/managed/Nota.App/MainWindow.axaml.cs · MainWindow.DetailWindow.cs   # type renames
src/managed/Nota.Application/Settings.cs        # PatternRowHeight
src/managed/Nota.Application/Localization/en.json   # pattern.* keys (drum_pattern.* migrated)
src/managed/Nota.Application/Input/ShortcutLayout.cs   # new gestures (nota-shortcuts)

tests/Nota.SmokeTest/PatternGridTests.cs        # + registration in Program.cs
CHANGELOG.md · FEATURES.md                      # + ../nota-docs via nota-docs
```

**Structure Decision**: The logic sits in `Nota.Presentation` next to `DrumPads`/`PianoRowMap`, so the smoke test can reach it. Only Avalonia code stays in `Nota.App`. `DrumPatternView.cs` is deleted, not kept alongside, because there is one Pattern tab.

## Implementation phases

1. **Logic first, tested**: `StepResolution`, `ResolutionDetector`, `PatternNoteEdits`, `RowBuilder`, `PatternRowStore` and the sidecar. `PatternGridTests` covers SC-002, SC-003, SC-006 and SC-007 at the logic level.
2. **Lane**: `PatternLane` renders the steps by time, with the velocity fill, the off-grid marks and the playhead. It handles the gestures from the contract through explicit pointer capture.
3. **Rows and header**: `PatternRowHeader` (rename, pitch, menu, audition), and the header (All rows, row height, Clear, pages, unmapped notes).
4. **Wiring**: the tab gate for any MIDI clip, `BuildPatternView`, sidecar save and load, and the preference.
5. **Docs and gates**: `en.json`, Shortcuts screen, CHANGELOG, FEATURES, user docs and screenshots. `scripts/build-win.ps1` green, and the PR evidence uses before/after screenshots (nota-pr).

## Risks

- **Undo after a re-pitch** leaves notes on a pitch without a row. This is handled by the "other pitches · Add rows" readout (R6), and it is tested.
- **Detection surprises** on humanised MIDI. The ±1/64-beat tolerance is used, the fallback never moves notes, and the user can always override per row.
- **Long clips × 1/32T** means many steps. Paging keeps the finest row at or above the minimum step width (spec edge case). The lane is one control, so the cost is drawing, not layout.

## Complexity Tracking

None. No constitution violations.
