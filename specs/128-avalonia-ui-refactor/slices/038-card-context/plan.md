# Plan · Own refresh registrations per card

**Prerequisites** — [008](../008-tabs/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Bound registrations to exactly one card lifetime. Separate factory selection from per-instance state. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

**Required trace** — card refresh with repeated rebuilds. Record per-run p50/p95/p99, allocations, dropout delta and applicable lifecycle counters using [the matched protocol](../../quickstart.md#performance-comparison). Investigate >10% p95 regression in two of three pairs, repeated tail spikes or any new dropout. Reject unexplained sustained changes.

## Review boundary

- `src/managed/Nota.App/DeviceCards/DeviceCardContext.cs`
- `src/managed/Nota.App/DeviceCards/CardLayout.cs`
- `src/managed/Nota.App/DeviceCards/DeviceCardFactory.cs`
- `src/managed/Nota.App/DeviceCards/DeviceParamControls.cs`
- `src/managed/Nota.App/ScopeWindow.cs`
- `src/managed/Nota.Presentation/ParamPickerModel.cs`

Review the listed historical paths and their successors, including related assets. Scope registry updates to these decisions in `tests/Nota.ArchitectureTests/Inventory/devices.tsv`. Reconcile renames against the live tree.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
