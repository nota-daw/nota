# Plan · Keep linked clip movement consistent

**Prerequisites** — [005](../005-detail/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Capture original rows on press. Use one pure validity calculation for preview and drop. Keep capture and drawing in the lane. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

**Required trace** — Arrangement group move and copy. Record per-run p50/p95/p99, allocations, dropout delta and applicable lifecycle counters using [the matched protocol](../../quickstart.md#performance-comparison). Investigate >10% p95 regression in two of three pairs, repeated tail spikes or any new dropout. Reject unexplained sustained changes.

## Review boundary

- `tests/Nota.SmokeTest/ArrangementMovesTests.cs`
- `tests/Nota.ModularUiTest/ArrangementClipCopyChecks.cs`

- `tests/Nota.UnitTests/Arrangement/GroupMoveTests.cs`
- `src/managed/Nota.Presentation/Arrangement/GroupMovePolicy.cs`
- `src/managed/Nota.App/ArrangementView.LaneControl.cs`
- `tests/Nota.ModularUiTest/Program.cs`
- `src/managed/Nota.App/MainWindow.Detail.cs`

Use the source and test touch points in the local task list. Do not verify unrelated areas.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
