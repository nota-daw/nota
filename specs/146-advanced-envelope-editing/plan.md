<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Implementation Plan: Advanced envelope editing

**Branch**: `feat/116-advanced-envelope-editing` | **Date**: 2026-12-23 | **Spec**: [`spec.md`](spec.md)

**Input**: [`spec.md`](spec.md), [`mockup.html`](mockup.html) (agreed 2026-12-23)

## Summary

Selection and group editing are added to the one envelope editor that audio and MIDI clips
already share (`ClipEnvelopeEditor`, specs/145). The maths is pure and lives in
`Nota.Application/Editing`; the editor keeps the pointer, drawing and focus. Every write goes
through `LiveEnvelopeEdit`, so it is heard while it lasts and is one undo step. **No engine and
no project-format change.** Decisions and rejected alternatives: [`research.md`](research.md).

## Technical Context

**Language/Version**: C# / .NET 10 (managed app)

**Primary Dependencies**: Avalonia, already used; none new

**Storage**: N/A. Points keep their stored form; the selection and copied points live in memory

**Audio-Thread Impact**: none. Edits use the existing envelope setters, which publish immutable
snapshots (AR-5)

**Testing**: `tests/Nota.UnitTests/Editing` (maths), `tests/Nota.ModularUiTest`
(`--envelope-editing`: real views, real pointer and keys), `tests/Nota.SmokeTest`
(`--envelope-editing`: resets and saving), `tests/Nota.ArchitectureTests`

**Target Platform**: Windows, macOS, Linux desktop

**Project Type**: desktop app

**Performance Goals**: a drag of 1,000 selected points without visible lag, heard within 100 ms (SC-005)

**Constraints**: the ceilings in `tests/Nota.ArchitectureTests/Baseline.json` may only fall.
`MainWindow`, `AudioClipEditorView` and its `WaveformView` are at theirs, so new code goes into
new small types and existing envelope code moves out of these views (R9)

**Scale/Scope**: eight stories; about 10 new source files and 12 changed

## Constitution Check

| Principle | Status |
|---|---|
| 0 Issue first | #116 |
| I Real-time safety | Pass: nothing runs on the audio thread |
| II Boundaries | Pass: no new `nota_*` import; the app uses `ClipCollection` |
| III Licensing | Pass: SPDX headers, no dependency |
| IV Verification | Unit, UI and smoke tests extended |
| V One logical change | One theme; stories land in priority order and work alone |
| VI Docs | CHANGELOG, FEATURES.md, Shortcuts, user docs EN + RU |
| VII Spec and mockup first | Done |
| IX Native gates | N/A: no native code |

Re-checked after design: no violations.

## Project Structure

### Documentation (this feature)

```text
specs/146-advanced-envelope-editing/
├── mockup.html  spec.md  plan.md  research.md  data-model.md  quickstart.md
├── checklists/requirements.md
└── tasks.md
```

### Source Code (repository root)

```text
src/managed/
├── Nota.Application/
│   ├── Editing/EnvelopeSelection.cs     # new: points with their selection; move (US1)
│   ├── Editing/EnvelopeTransform.cs     # new, US3: stretch, scale, tilt, reverse, flip
│   ├── Editing/AutomationCut.cs         # new, US4: cuts a line without changing its shape
│   ├── Editing/EnvelopeRange.cs         # new, US4: edge pairs, range move and reset
│   ├── Editing/EnvelopeClipboard.cs     # new, US5: copy, paste, merge
│   ├── Editing/EnvelopeSegments.cs      # new, US6: straight, curve and step between selected points
│   ├── Editing/EnvelopeShapes.cs        # new, US7
│   ├── Editing/EnvelopeCleanUp.cs       # new, US8
│   ├── Input/{KeyScope,KeyActionCatalog,ShortcutLayout,KeyBindings}.cs
│   └── Localization/en.json
└── Nota.App/
    ├── ClipEnvelopeEditor.cs            # gestures, selection, commands
    ├── ClipEnvelopeDrawing.cs           # new: line, points, frame, read-out, empty state
    ├── EnvelopeKeys.cs                  # new: keys and Edit commands of a focused envelope
    ├── EnvelopeMenus.cs                 # new: right-click menu, Reset menu
    ├── ClipEnvelopes.cs                 # new: the kinds of envelope, reading, writing and reset
    ├── EnvelopeCopies.cs                # new, US5: cut, copy, paste and duplicate, and their status texts
    ├── EnvelopeHandles.cs               # new, US3: the frame, its handles and the anchor line
    ├── EnvelopeFields.cs                # new, US3 and US6: the panel's number fields
    ├── EnvelopePointsSection.cs         # new, US6: Position, Value, Line, Curve
    ├── ClipEditor/EnvelopeRuler.cs      # new, US6: positions as the ruler writes them, and typed ones
    ├── EnvelopePanel.cs                 # new, US3 and US6…US8: the four panel sections
    ├── AudioClipEditorView.cs, ClipEditorView.cs
    └── MainWindow.{Commands,Input}.cs   # route Edit commands and the key scope
tests/  Nota.UnitTests/Editing, Nota.ModularUiTest/EnvelopeSelectionChecks.cs, Nota.SmokeTest
```

**Structure Decision**: maths that needs no view goes to `Nota.Application/Editing` and is
unit-tested there. Both clip editors host the same `ClipEnvelopeEditor`.

## Complexity Tracking

None.
