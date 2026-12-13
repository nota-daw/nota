# Verification — LILT pitch regeneration

- Slug lilt-pitch-regeneration
- Date 2026-12-13
- Fix [fix.md](fix.md)
- Result verified

## Summary

Both failures reproduced before the patch now pass. The Remove and Generate buttons work on the same selection, including notes that end up with no remaining expression.

## Checks performed

| Check | Command or action | Result |
| --- | --- | --- |
| Inspector, stale work, mixed controls, independent retakes | Nota.ModularUiTest --lilt-editor with ONNX Runtime 1.23.2 | Pass |
| Inline curves and note edits | Nota.ModularUiTest --piano-roll-pitch | Pass |
| Inference fixtures | Nota.SmokeTest --lilt with five reference takes | Pass |
| Routing, save and load, localization | Nota.SmokeTest --mpe | Pass |
| Windows Release app | dotnet build src/managed/Nota.App/Nota.App.csproj -c Release --no-restore | Pass, 26 warnings and zero errors |
| Whitespace | git diff --check | Pass |

## Output excerpts

- Latest depth wins and one gesture commits once without rerolling.
- A pending parameter edit cannot restore removed pitch.

## Residual risks

Tests cover a headless editor and the live note callback. Physical instrument playback and the full cross-platform suite were not run for this patch.
