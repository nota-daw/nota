# Bug fix — LILT pitch regeneration

- Slug lilt-pitch-regeneration
- Fixed 2026-12-13
- Assessment [assessment.md](assessment.md)
- Status applied

## Summary

Explicit generation replaces the previous generated performance. Fader adjustments keep each note's existing seeds. The editor previews expression during a gesture and commits once.

## Changes

| File | Change |
| --- | --- |
| PianoRollView.Lilt.cs | Separate fresh generation from adjustments, subtract manual vibrato and serialize work. |
| ClipPropsView.Lilt.cs | Coalesce fader events, cancel obsolete edits and show generation feedback near the button. |
| PianoRollView.Expression.cs | Draw the pending preview in the Bend lane and inline. |
| en.json | Explain live edits and explicit generation in the button tooltip. |
| tests/Nota.ModularUiTest/Program.cs | Exercise the actual inspector, the live path and the two failing regression cases. |

## Tests added or updated

The headless editor checks cover empty notes, authored offsets, old manual vibrato, repeated generation, live dragging, mixed selections and cancellation.

## Local verification

The Release editor and inline drawing tests passed on Windows using the supplied ONNX models.

## Deviations from assessment

Expanded the change to the expression drawing path and localization for live preview and discoverability. A clean remove followed by generate already succeeded in isolation. Repeated generation and residual manual modulation failed before the fix.
