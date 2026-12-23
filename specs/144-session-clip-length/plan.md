# Implementation Plan: Session clip length you can find and set freely

**Branch**: `feat/315-461-session-clip-length` | **Date**: 2026-12-22 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/144-session-clip-length/spec.md`

## Summary

Three more ways to set a Session slot's loop length — a ruler handle in the clip editor, a
typed / draggable Length well with longer presets in the Session inspector, and Double /
Halve length in the slot menu — plus hiding the dead Notes | Envelopes switch for Session
slots. Everything reuses existing pieces: the engine's `Session.SetSlotLength` (already one
undo step, saved with the project), the piano roll's ruler edge-trim gesture, the clip
editor's `ClipBeatField` and `BeatText.ParseDuration`. A small pure helper,
`SessionClipLength`, holds the range and the double / halve arithmetic so it can be unit
tested.

## Nota: Read Before Planning

- **UI work** → [`DESIGN.md`](../../DESIGN.md) and the `nota-design` skill; the mockup is
  [`mockup.html`](mockup.html).
- **Anything** → [`CONTRIBUTING.md`](../../CONTRIBUTING.md).

## Technical Context

**Language/Version**: C# / .NET 10 (managed app only)

**Primary Dependencies**: Avalonia (existing). No new dependency.

**Storage**: none new — the slot length is already saved in the project.

**Audio-Thread Impact**: None. Length edits go through the existing
`nota_session_set_slot_length` (an immutable graph republish, AR-5).

**Testing**: `tests/Nota.UnitTests` (xUnit) for `SessionClipLength`;
`tests/Nota.ModularUiTest` (headless Avalonia checks) for the hidden switch and the ruler
handle; `scripts/build.sh` smoke test unchanged.

**Target Platform**: Windows, macOS, Linux desktop.

**Project Type**: desktop app.

**Performance Goals**: n/a (UI gestures; one engine call per commit).

**Constraints**: a ruler drag commits once on release (one undo step); no per-move engine
writes.

**Scale/Scope**: ~6 files in `Nota.App`, 1 new file in `Nota.Application/Editing`, strings,
tests, docs.

## Constitution Check

| Principle | Status |
|-----------|--------|
| 0 Issue first | #315, #461 (milestone 0.63.2) |
| I Real-time safety | no audio-thread code touched |
| II Boundary discipline | no new `nota_*` import; uses `Nota.Engine.Session` |
| III Licensing | new files carry the SPDX header; no dependency |
| IV Verification gate | `scripts/build.sh` (smoke) + unit + UI checks |
| V One logical change | one PR: "Session clip length" (both issues are the Session clip in the clip editor / inspector) |
| VI Docs in sync | CHANGELOG, FEATURES.md (`nota-features`), user docs Session page (`nota-docs`) |
| VII Spec + mockup | spec.md, mockup.html |
| IX Native gates | no native code |

Post-design re-check: unchanged, all pass.

## Design

### 1 · `SessionClipLength` (new, `Nota.Application/Editing/SessionClipLength.cs`)

```text
MinBeats = 0.25, MaxBars = 256
MaxBeats(bpb)              = MaxBars * bpb
InRange(beats, bpb)        = MinBeats - eps <= beats <= MaxBeats(bpb) + eps
Doubled(beats, bpb) → double?   (null when 2·beats is out of range)
Halved(beats, bpb)  → double?   (null when beats/2 is out of range)
Presets(bpb)        → beats of 1, 2 beats and 1, 2, 4, 8, 16, 32, 64 bars
```

### 2 · Ruler handle for a Session slot (`PianoRollView.cs`, `MainWindow.Detail.cs`)

- New `PianoRollView.CommitEndTrim : Func<double, bool>?` — "the active clip's end moved to
  this length". Used when `CommitBoundaryTrim` is null (Session slot).
- `RulerLane.BoundaryHit` accepts the right edge when either hook is set, the left edge only
  with `CommitBoundaryTrim`. The handle drawing follows: both edges with
  `CommitBoundaryTrim`, the end only with `CommitEndTrim`.
- Release: `CommitBoundaryTrim(clip, start, length)` as today, else `CommitEndTrim(length)`.
- `CanAutoExpand` is unchanged (still needs `CommitBoundaryTrim`), so auto-expand does not
  start acting on Session slots in this change.
- The drag's maximum stays open on the right as today; the host clamps / refuses out of
  range (`SessionClipLength.InRange`).
- `MainWindow.Detail` (Session roll): `CommitEndTrim = len => geometry.Resize(len)` and,
  after success, refresh the editor's Clip panel. `SessionGeometry.Resize` gains the range
  check.

### 3 · Inspector Length well (`SessionView.Inspector.cs`)

- The Length cell becomes a `ClipBeatField` (drag ±1 beat / Shift 16th, double-click to type,
  `BeatText.ParseDuration` in the project meter) joined to a ▾ chip that opens the presets
  (`SessionClipLength.Presets`, labels from `FormatLength`).
- Setter: `InRange` → `Session.SetSlotLength` → `RefreshSlot`; returns false otherwise so the
  well shows the current value again.

### 4 · Slot menu (`SessionView.Grid.cs`)

- For a filled slot on an instrument column (a MIDI slot), a group after Edit / Rename:
  *Double length* and *Halve length*, enabled when `Doubled` / `Halved` is non-null.

### 5 · Hide Envelopes switch (`ClipEditorView.cs`)

- When `_envOverlay is null` (a Session slot), `tabs.IsVisible = false` instead of
  `Inactive.Set(tabs, true)`; `MidiClipToolbar` must lay out without it (check the
  dock-tabs border it wraps the switch in).

### 6 · Strings, docs

- `en.json`: `session.grid.double_length`, `session.grid.halve_length`,
  `session.inspector.length_presets`; the presets reuse `FormatLength` labels. The ruler
  gesture's help (`preferences.midi_boundary_drag_help`) names Session clips too.
- CHANGELOG `[Unreleased]` (Added / Changed), FEATURES.md, nota-docs Session view page
  (EN + RU).

## Project Structure

### Documentation (this feature)

```text
specs/144-session-clip-length/
├── spec.md
├── mockup.html
├── plan.md
├── research.md
├── quickstart.md
├── checklists/requirements.md
└── tasks.md
```

No `data-model.md` (no new data: the slot length exists) and no `contracts/` (no new
external interface; the C ABI and MCP tools are unchanged).

### Source Code (repository root)

```text
src/managed/Nota.Application/Editing/SessionClipLength.cs      (new)
src/managed/Nota.Application/Localization/en.json
src/managed/Nota.App/PianoRollView.cs                          (CommitEndTrim, ruler)
src/managed/Nota.App/MainWindow.Detail.cs                      (Session roll wiring)
src/managed/Nota.App/SessionView.Inspector.cs                  (Length well)
src/managed/Nota.App/SessionView.Grid.cs                       (slot menu)
src/managed/Nota.App/ClipEditorView.cs                         (hide switch)
tests/Nota.UnitTests/Editing/SessionClipLengthTests.cs         (new)
tests/Nota.ModularUiTest/MidiToolbarChecks.cs                  (switch hidden / shown)
CHANGELOG.md, FEATURES.md, ../nota-docs (Session view page)
```

## Complexity Tracking

None.
