# Plan · Keep effect visualizers isolated

**Prerequisites** — [007](../007-appearance/spec.md), [008](../008-tabs/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Separate graph inputs from local drawing. Preserve effect-specific units and animation lifetimes. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

**Required trace** — effect redraw while switching cards. Record per-run p50/p95/p99, allocations, dropout delta and applicable lifecycle counters using [the matched protocol](../../quickstart.md#performance-comparison). Investigate >10% p95 regression in two of three pairs, repeated tail spikes or any new dropout. Reject unexplained sustained changes.

## Review boundary

- `src/managed/Nota.App/Controls/DelayViews.cs`
- `src/managed/Nota.App/Controls/BeatRepeatViews.cs`
- `src/managed/Nota.App/Controls/ChamberViews.cs`
- `src/managed/Nota.App/Controls/ChorusViews.cs`
- `src/managed/Nota.App/Controls/CrushViews.cs`
- `src/managed/Nota.App/Controls/FlangerViews.cs`
- `src/managed/Nota.App/Controls/ForgeViews.cs`
- `src/managed/Nota.App/Controls/LensViews.cs`
- `src/managed/Nota.App/Controls/OrbitViews.cs`
- `src/managed/Nota.App/Controls/PhaserViews.cs`
- `src/managed/Nota.App/Controls/PrismViews.cs`
- `src/managed/Nota.App/Controls/ReverbViews.cs`
- `src/managed/Nota.App/Controls/ShutterViews.cs`
- `src/managed/Nota.App/Controls/StrataWave.cs`
- `src/managed/Nota.App/Controls/UtilityViews.cs`
- `src/managed/Nota.App/Controls/ValveViews.cs`
- `src/managed/Nota.App/Controls/VintageViews.cs`
- `src/managed/Nota.App/Controls/WaveIcon.cs`

Review the listed historical paths and their successors, including related assets. Scope registry updates to these decisions in `tests/Nota.ArchitectureTests/Inventory/shared.tsv`. Reconcile renames against the live tree.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
