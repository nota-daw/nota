# Plan · Preserve global graph routes and hidden polling

**Prerequisites** — [005](../005-detail/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Separate graph selection and scope lifetime from canvas gestures. Resolve connection rules for global CV, MIDI and sidechain edges. Re-run existing GlobalPollingChecks. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

**Required trace** — local and global graphs with scopes shown and hidden. Record per-run p50/p95/p99, allocations, dropout delta and applicable lifecycle counters using [the matched protocol](../../quickstart.md#performance-comparison). Investigate >10% p95 regression in two of three pairs, repeated tail spikes or any new dropout. Reject unexplained sustained changes.

## Review boundary

- `src/managed/Nota.App/ModularView.cs`
- `src/managed/Nota.App/MainWindow.Modular.cs`
- `src/managed/Nota.App/ModularGlobalGraph.cs`
- `src/managed/Nota.App/ModularView.Cards.cs`
- `src/managed/Nota.App/ModularView.Global.cs`
- `src/managed/Nota.App/ModularView.GlobalCv.cs`
- `src/managed/Nota.App/ModularView.GlobalMidi.cs`
- `src/managed/Nota.App/ModularView.GlobalRouting.cs`
- `src/managed/Nota.App/ModularView.GlobalSidechain.cs`
- `src/managed/Nota.App/ModularView.Picker.cs`
- `src/managed/Nota.App/ModularView.Scope.cs`
- `src/managed/Nota.App/ModularWindow.cs`
- `src/managed/Nota.Presentation/ModularBrowserItems.cs`

Review the listed historical paths and their successors, including related assets. Scope registry updates to these decisions in `tests/Nota.ArchitectureTests/Inventory/modular.tsv`. Reconcile renames against the live tree.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
