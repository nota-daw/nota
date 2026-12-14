# Bug assessment — LILT pitch regeneration

- Slug lilt-pitch-regeneration
- Created 2026-12-13
- Source user report, issue #1240
- Verdict valid
- Severity medium, affects repeat edits in the piano roll

## Report

After removing old pitch, generation can appear ineffective. Existing pitch data does not update reliably and parameter changes should be immediate.

## Reproduction

Generate pitch, press Generate again with identical parameters, then move Depth without pressing the button. Compare the curve. Try converting an existing manual vibrato to LILT and regenerating after removal.

## Suspected code paths and root cause

ClipPropsView.Lilt.cs reads faders only on click. PianoRollView.Lilt.cs reuses all seeds on Apply, including an explicit repeat. Manual vibrato has a tagged layer but no LiltState, so Apply adds both curves. Confidence high for these paths. A general failure on every clean removal is unconfirmed.

## Proposed remediation and tests

Distinguish fresh generation from live adjustment. Preserve authored bends, remove only the prior generated layer, keep per-note controls on mixed selections, and preview slider edits with one final commit. Test clean removal, manual data, repeated generation, stale selections and live gestures in tests/Nota.ModularUiTest/Program.cs.

## Risks

Concurrent inference must never reapply removed data or target a new selection. Avoid generating an undo entry for each pointer movement.
