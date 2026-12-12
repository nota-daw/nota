# Plan · Retain instrument visual feedback

**Prerequisites** — [007](../007-appearance/spec.md), [008](../008-tabs/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Isolate repeated waveform projections. Preserve instrument-specific hit regions. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

**Required trace** — instrument visual feedback. Record per-run p50/p95/p99, allocations, dropout delta and applicable lifecycle counters using [the matched protocol](../../quickstart.md#performance-comparison). Investigate >10% p95 regression in two of three pairs, repeated tail spikes or any new dropout. Reject unexplained sustained changes.

## Review boundary

- `src/managed/Nota.App/Controls/AuroraTableView.cs`
- `src/managed/Nota.App/Controls/AuroraLfoStrip.cs`
- `src/managed/Nota.App/Controls/ConsortViews.cs`
- `src/managed/Nota.App/Controls/FluxReactScope.cs`
- `src/managed/Nota.App/Controls/FluxVectorPad.cs`
- `src/managed/Nota.App/Controls/GrainShapeIcon.cs`
- `src/managed/Nota.App/Controls/GrainWaveViz.cs`
- `src/managed/Nota.App/Controls/KeysViews.cs`
- `src/managed/Nota.App/Controls/MonolithViews.cs`
- `src/managed/Nota.App/Controls/OperatorAlgoViz.cs`
- `src/managed/Nota.App/Controls/PadWave.cs`
- `src/managed/Nota.App/Controls/PendulumViews.cs`
- `src/managed/Nota.App/Controls/PentadViews.cs`
- `src/managed/Nota.App/Controls/PhysicalViews.cs`
- `src/managed/Nota.App/Controls/RhythmViews.cs`
- `src/managed/Nota.App/Controls/SynthViz.cs`
- `src/managed/Nota.App/Controls/TwinViews.cs`
- `src/managed/Nota.App/Controls/VoltEnv.cs`
- `src/managed/Nota.App/Controls/VoltMatrix.cs`

Review the listed historical paths and their successors, including related assets. Scope registry updates to these decisions in `tests/Nota.ArchitectureTests/Inventory/shared.tsv`. Reconcile renames against the live tree.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
