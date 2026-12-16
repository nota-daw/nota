# Plan · Preserve multi-clip note ownership and audition

**Prerequisites** — [010](../010-stretch/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Separate selection and note preview cancellation from pointer handling. Retain the existing follow behavior and viewport limits. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

**Required trace** — playback follow and multi-clip preview. Record per-run p50/p95/p99, allocations, dropout delta and applicable lifecycle counters using [the matched protocol](../../quickstart.md#performance-comparison). Investigate >10% p95 regression in two of three pairs, repeated tail spikes or any new dropout. Reject unexplained sustained changes.

## Review boundary

- `tests/Nota.SmokeTest/FoldTests.cs`
- `tests/Nota.UnitTests/PianoRowMapTests.cs`
- `tests/Nota.ModularUiTest/Program.cs`
- `tests/Nota.ModularUiTest/PianoRollFollowChecks.cs`
- `tests/Nota.ModularUiTest/PianoRollViewportChecks.cs`

- `src/managed/Nota.App/PianoRollView.cs`
- `src/managed/Nota.App/PianoRollView.ClipStrip.cs`
- `src/managed/Nota.App/PianoRollView.Fold.cs`
- `src/managed/Nota.App/PianoRollView.Follow.cs`
- `src/managed/Nota.App/PianoRollView.References.cs`
- `src/managed/Nota.App/PianoRollView.Tools.Strokes.cs`
- `src/managed/Nota.App/PianoRollView.Tools.cs`
- `src/managed/Nota.Presentation/PianoRowMap.cs`

Review the listed historical paths and their successors, including related assets. Scope registry updates to these decisions in `tests/Nota.ArchitectureTests/Inventory/piano.tsv`. Reconcile renames against the live tree.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
