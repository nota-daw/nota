# Implementation Plan: Clip editor drawing tools and a lighter layout

**Branch**: `feat/clip-editor-drawing-tools-1224` | **Date**: 2026-12-08 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/125-clip-editor-drawing-tools/spec.md`

## Summary

Seven edit tools for the piano roll, its controller and MPE expression lanes and the audio
envelope, segment bending in every curve lane, a compact Track-mode clip strip, and a
clip editor reduced to one header row, a status line and one side panel with a section rail
that never scrolls (on the left by default). Approach ([research.md](research.md)): keep
every existing gesture path (placement, overwrite, controller strokes, the note mute flag)
and add the tools as pure stroke functions in `Nota.Application/Editing/EditTools/` that new
view partials route pointers into; replace the two-column side-panel flow with a rail panel
driven by a pure layout function. UI-only apart from one additive C ABI call that clears a
clip's arrangement loop (US10). Delivered as three
pull requests.

## Nota: Read Before Planning

Consult the matching source of truth before designing:

- **Engine work** → not touched by this feature.
- **UI work** → [`DESIGN.md`](../../DESIGN.md) (Studio design language) and the `nota-design` skill.
- **Anything** → [`CONTRIBUTING.md`](../../CONTRIBUTING.md): licensing, dependency policy, PR expectations.

## Technical Context

**Language/Version**: C# / .NET 10 (managed app only)

**Primary Dependencies**: Avalonia (existing); no new dependency

**Storage**: app settings (`Settings.cs`): panel side, per-kind panel shown/section, tool
options, Keep in scale. Project files unchanged.

**Audio-Thread Impact**: None. Every edit goes through the existing clip-edit commits
(`PianoRollView.Commit`, controller stroke commit, audio envelope/fade/split commands); the
mute flag already exists in `NotaNoteData`.

**Testing**: `tests/Nota.SmokeTest` (pure layout and stroke functions, key catalog,
`DesignTokenCheck`), plus the manual scenarios in [quickstart.md](quickstart.md)

**Target Platform**: Windows, macOS, Linux desktop

**Project Type**: desktop app

**Performance Goals**: pointer-to-paint under one frame at 60 fps during a Paint or Erase
drag across a 64-bar clip with 2,000 notes (hit-testing by visible range, not all notes)

**Constraints**: no scroll bar in the side panel at ≥ 240 px; no colour literals or
snapshots; sentence-case labels; every icon a `Glyph`; every key a catalog binding

**Scale/Scope**: ~7 tools × 3 surfaces (grid, lanes, audio envelope); 2 editors; ~15 new
glyphs; 3 PRs

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Principle | Status | Notes |
|---|---|---|
| 0. Approved issue first | Pass | #1224 carries `approved`; #554 folded into PR 2 |
| I. Real-time audio safety | Pass | UI-only; edits use existing commit paths; clearing a loop republishes the track like setting one |
| II. Boundary discipline | Pass | One additive C ABI function (`nota_clip_clear_arrangement_loop`), no type change (`muted` already in `NotaNoteData`) |
| III. Licensing hygiene | Pass | No dependency; new files get the SPDX header |
| IV. Verification gate | Pass | Smoke test extended for the pure layout and stroke code |
| V. One logical change per PR | Pass | Three PRs: layout; core tools; more tools |
| VI. Docs in sync | Planned | CHANGELOG, FEATURES (nota-features), manual (nota-docs), Shortcuts (nota-shortcuts), DESIGN.md per PR |
| VII. Spec-first | Pass | This spec and plan |
| VIII. Safety rules not weakened | Pass | — |
| IX. Native gates | Pass | One small native addition (US10): `clang-format`, strict warnings, headers unchanged in size class |

Re-check after Phase 1: unchanged. One design-guide exception (moving clip-editor controls)
is approved by #1224 and recorded in DESIGN.md § Accepted exceptions (R11) — a style-guide
rule, not a constitution principle.

## Project Structure

### Documentation (this feature)

```text
specs/125-clip-editor-drawing-tools/
├── plan.md              # This file
├── research.md          # Phase 0
├── data-model.md        # Phase 1
├── quickstart.md        # Phase 1
├── contracts/
│   └── ui-contract.md   # Phase 1
├── checklists/
│   └── requirements.md
└── tasks.md             # Phase 2 (/speckit-tasks)
```

### Source Code (repository root)

```text
src/managed/
├── Nota.Application/
│   ├── Editing/ClipStripLayout.cs    # NEW (PR 1): pure rows / layers / overflow for the clip strip
│   ├── Editing/SegmentBend.cs        # NEW (PR 2): pure segment hit + bend from pointer (wraps AutomationCurve.FromMidpoint)
│   ├── Editing/EditTools/            # NEW (PR 2–3): EditTool, ToolOptions, PaintStroke,
│   │                                 #   LineStroke, HitSet, ScaleSnap, Chords — pure, smoke-tested
│   ├── Input/KeyActionCatalog.cs     # PR 2–3: clip.tool.select … clip.tool.mute (1–7)
│   ├── Input/ShortcutLayout.cs       # PR 2–3: right-click delete as a gesture row
│   ├── Settings.cs                   # PR 1: ClipPanelSide, ClipPanelShown/Section; PR 2–3: tool options, KeepInScale
│   └── Localization/en.json          # every new label and hint
└── Nota.App/
    ├── ClipEditor/
    │   ├── PanelSections.cs          # NEW (PR 1): pure Stack / Single / SingleWithOverflow plan
    │   ├── ClipSidePanel.cs          # NEW (PR 1): rail + content, side-aware
    │   ├── ClipStatusLine.cs         # NEW (PR 1): tool hint + selection / file info
    │   ├── ToolPalette.cs            # NEW (PR 2): palette + current tool's options strip
    │   └── PanelColumns.cs           # REMOVED (PR 1), with ClipPanelColumns.cs
    ├── ClipEditorKit.cs              # PR 1: one-row header; Inspector()/Sections() replaced
    ├── ClipEditorView.cs             # PR 1: header, panel, status line; Tools toggle goes
    ├── ClipPropsView.cs              # PR 1: split into Clip and Notes sections (strip removed)
    ├── MidiToolsView.cs              # PR 1: becomes the Generate section (list → dropdown)
    ├── AudioClipEditorView.cs        # PR 1: inspector → side panel; PR 2–3: tools via a partial
    ├── AudioClipEditorView.Tools.cs  # NEW (PR 2)
    ├── PianoRollView.cs              # PR 1: scale rows, keyboard labels, out-of-scale hatch
    ├── PianoRollView.Tools.cs        # NEW (PR 2): tool routing into NoteGrid / lanes
    ├── PianoRollView.ControllerLanes.cs # PR 2–3: Draw / Line / Erase in lanes
    ├── PianoRollView.Controllers.cs  # PR 2: segment bend (drag a segment, double-click straightens)
    ├── PianoRollView.Expression.cs   # PR 2: Select / Draw / Erase in Bend, Pressure, Slide; PR 3: Paint, Line
    ├── PianoRollView.ClipStrip.cs    # PR 1: one row per track, layered overlaps, 3-row cap, +N and clip menus
    ├── ClipEditorView.cs (EnvCanvas) · ArrangementView.AutoEditor.cs # PR 2: share SegmentBend hit and cursor
    ├── PreferencesWindow.Editing.cs  # PR 1: Clip panel Left | Right
    ├── PreferencesWindow.Shortcuts.cs # PR 2–3: tool keys, Shift+key secondary, Tab hold shown
    └── Controls/Glyph.cs             # PR 1–3: new GlyphKinds (tools, rail sections, panel side)

tests/Nota.SmokeTest/
├── ClipEditorTests.cs                # PR 1: PanelColumns cases → PanelSections
├── EditToolTests.cs                  # NEW (PR 2–3)
└── KeyBindingTests.cs                # PR 2: tool keys, no conflicts

DESIGN.md                             # PR 1: § Editor settings strip, § Audio editor, § Accepted exceptions
CHANGELOG.md, FEATURES.md             # each PR
```

**Structure Decision**: Managed app only. Pure, Avalonia-free logic in
`Nota.Application/Editing/EditTools/` and `Nota.App/ClipEditor/PanelSections.cs` (linked by
the smoke test, like `PanelColumns` today); views gain focused partials instead of growing
`PianoRollView.cs` (4,081 lines) and `AudioClipEditorView.cs` (2,087 lines).

## Phases and pull requests

**PR 1 — Layout (US1, US2, US6, US7, US10)**: `ClipStripLayout` and the compact Track-mode strip;
`PanelSections` + `ClipSidePanel` + status line; one-row
header for both editors; `ClipPropsView` → Clip and Notes sections; `MidiToolsView` →
Generate section; audio inspector → panel sections; panel side setting; Hear toggle; scale
rows, keyboard labels and out-of-scale hatch; remove `ColumnFlow`/`SectionColumns`/
`PanelColumns`; Start, Length and Loop editable in the Clip section through `ClipGeometry`
hooks (move, trim, set or clear the arrangement loop; the Session slot length), with one
additive engine call, `nota_clip_clear_arrangement_loop` (the engine could set a loop but not
clear one); DESIGN.md sections; docs. No tool palette yet.

**PR 2 — Select, Draw, Erase (US3, US8 part, US9; closes #554)**: `SegmentBend` in the
piano roll's lanes and the same hit/cursor in the clip envelopes, audio envelope and
arrangement automation (which already bend); Select/Draw/Erase in the MPE lanes; `EditTool`,
tool options, palette,
`1`/`2`/`5` (and the rest reserved in the catalog only when their tools land), primary and
secondary tool with the Tab hold (a tap still cycles the detail tabs),
Esc, right-click delete; grid, lanes and audio envelope for these three tools. Check #1185
(CC redraw) first, since lane Draw rides on that path.

**PR 3 — Paint, Line, Split, Mute, chords, keep in scale (US4, US5, US8 part)**: the
remaining strokes, options, keys `3`, `4`, `6`, `7`, audio fades and clip split; Paint and
Line in the MPE lanes.

## Risks

- **#1185** (CC redraw leaves points): lane Draw depends on the same stroke path — fix or
  confirm fixed before PR 2.
- **Multi-clip editing (specs/029)**: tools must respect note ownership; overwrite already
  does (`NoteOverwrite`), strokes must too.
- **Removing the two-column flow** changes `ClipEditorKit.Header`'s callers (`ClipEditorView`,
  `AudioClipEditorView`) and the editors in the detached detail window and on Session slots,
  which must all be checked.
- **Selected-note colour**: DESIGN.md says selected notes are orange; the mockup's light
  outline is not adopted — selection rendering stays as it is.

- **MPE points carry no curve** (`NotaExprPoint` is dim, beat, value): a per-segment bend
  there would change the C ABI. Out of scope; Line's Curve shape writes the bend as points.
  Expression edits store a new immutable curve per gesture, as today.
- **`PianoRollView.Expression.cs` is 654 lines**: tool routing goes in a new partial
  (`PianoRollView.Expression.Tools.cs`) rather than growing it.
- **Clip strip pick order**: stepping through layered clips must not fight the existing
  click-to-activate in `FocusTrackClip`.

## Complexity Tracking

No constitution violations.
