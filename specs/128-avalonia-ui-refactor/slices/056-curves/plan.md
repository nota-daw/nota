# Plan · Keep filter and EQ coordinates accurate

**Prerequisites** — [007](../007-appearance/spec.md), [008](../008-tabs/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Share equivalent coordinate transforms. Keep per-band state independent of hit testing. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

**Required trace** — filter and EQ curve dragging. Record per-run p50/p95/p99, allocations, dropout delta and applicable lifecycle counters using [the matched protocol](../../quickstart.md#performance-comparison). Investigate >10% p95 regression in two of three pairs, repeated tail spikes or any new dropout. Reject unexplained sustained changes.

## Review boundary

- `src/managed/Nota.App/Controls/FilterGraphBase.cs`
- `src/managed/Nota.App/Controls/AutoFilterCurve.cs`
- `src/managed/Nota.App/Controls/AutoFilterViews.cs`
- `src/managed/Nota.App/Controls/AutoShiftViews.cs`
- `src/managed/Nota.App/Controls/CeilingViews.cs`
- `src/managed/Nota.App/Controls/CompViews.cs`
- `src/managed/Nota.App/Controls/CompViz.cs`
- `src/managed/Nota.App/Controls/DynamicEqCurve.cs`
- `src/managed/Nota.App/Controls/Eq3Views.cs`
- `src/managed/Nota.App/Controls/Eq8MatchHelper.cs`
- `src/managed/Nota.App/Controls/Eq8Views.cs`
- `src/managed/Nota.App/Controls/EqBottomDock.cs`
- `src/managed/Nota.App/Controls/EqProCore.cs`
- `src/managed/Nota.App/Controls/VocoderGraph.cs`
- `src/managed/Nota.App/Controls/VoltFilter.cs`
- `src/managed/Nota.App/Theme/SplashArt/SplashArtComposer.cs`

Review the listed historical paths and their successors, including related assets. Scope registry updates to these decisions in `tests/Nota.ArchitectureTests/Inventory/shared.tsv`. Reconcile renames against the live tree.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
