# Tasks

## LILT extension
- [x] T001 [US1] Decode local ONNX models in Nota.Infrastructure/Ai and connect the Notes inspector in ClipPropsView.cs.
- [x] T002 [US1] Preserve layers during retakes in PianoRollView.Lilt.cs.
- [x] T003 [US2] Support inline drawing and retiming in PianoRollView.
- [x] T004 [US3] Persist routes and translate hosted note events in the native engine.
- [x] T005 Verify inference, routing, edit safety and document controls in CHANGELOG.md.

## Verification remaining after convergence review

- [ ] T006 [US3] Audition the hosted output described in quickstart.md with a licensed SWAM installation. Compare playback, Freeze and export.
- [ ] T007 Check strict native builds across supported configurations. Windows strict mode encountered existing MSVC C4251 diagnostics.

## Note duration and copies
- [x] T009 [US2] Recalculate generated note curves in PianoRollView.Expression.cs.
- [x] T010 [US2] Vary duplicate vibrato in PianoRollView.cs for keyboard, drag and paste.
- [x] T011 Verify frequency, release, copy isolation and gesture commit counts in Nota.ModularUiTest.

## Live pitch updates
- [x] T012 Fix repeated generation and manual-layer replacement in PianoRollView.Lilt.cs.
- [x] T013 Wire live controls in ClipPropsView.Lilt.cs with gesture-level undo.
- [x] T014 Test regeneration, mixed notes, stale edits and live preview in Nota.ModularUiTest.
