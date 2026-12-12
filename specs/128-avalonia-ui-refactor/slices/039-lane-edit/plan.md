# Plan · Keep clip edits and takes reversible

**Prerequisites** — [009](../009-group-move/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Separate trim state from pointer routing. Give take selection and linked edits distinct operation owners. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

**Required trace** — trim, linked edit and take selection. Record per-run p50/p95/p99, allocations, dropout delta and applicable lifecycle counters using [the matched protocol](../../quickstart.md#performance-comparison). Investigate >10% p95 regression in two of three pairs, repeated tail spikes or any new dropout. Reject unexplained sustained changes.

## Review boundary

- `src/managed/Nota.App/ArrangementView.LaneControl.cs`
- `src/managed/Nota.App/ArrangementView.ClipDrag.cs`
- `src/managed/Nota.App/ArrangementView.Groups.cs`
- `src/managed/Nota.App/ArrangementView.KeyMoves.cs`
- `src/managed/Nota.App/ArrangementView.Link.cs`
- `src/managed/Nota.App/ArrangementView.Takes.cs`

Review the listed historical paths and their successors, including related assets. Scope registry updates to these decisions in `tests/Nota.ArchitectureTests/Inventory/arrangement.tsv`. Reconcile renames against the live tree.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
