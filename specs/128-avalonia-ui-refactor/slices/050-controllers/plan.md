# Plan · Preserve controller dispatch order

**Prerequisites** — [005](../005-detail/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Make dispatch order and input ownership explicit. Separate learn state from routing and cleanup. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

**Required trace** — controller and mapping redraw. Record per-run p50/p95/p99, allocations, dropout delta and applicable lifecycle counters using [the matched protocol](../../quickstart.md#performance-comparison). Investigate >10% p95 regression in two of three pairs, repeated tail spikes or any new dropout. Reject unexplained sustained changes.

## Review boundary

- `src/managed/Nota.App/Controllers/ControllerService.cs`
- `src/managed/Nota.App/Controllers/ControlApplier.cs`
- `src/managed/Nota.App/Controllers/ControlCatcher.cs`
- `src/managed/Nota.App/Controllers/ControlPictogram.cs`
- `src/managed/Nota.App/Controllers/ControllerContextMenu.cs`
- `src/managed/Nota.App/Controllers/ControllerFocusOverlay.cs`
- `src/managed/Nota.App/Controllers/ControllerMappingWindow.cs`
- `src/managed/Nota.App/Controllers/ControllerSetupWindow.cs`
- `src/managed/Nota.App/Controllers/DevicePageEditor.cs`
- `src/managed/Nota.App/Controllers/ProtocolSurface.cs`
- `src/managed/Nota.App/Controllers/SetupFunctions.cs`
- `src/managed/Nota.App/InputSetupAccess.cs`
- `src/managed/Nota.App/MainWindow.Controllers.cs`
- `src/managed/Nota.App/MidiInputPick.cs`
- `src/managed/Nota.App/MidiInputPortsWindow.cs`
- `src/managed/Nota.App/MidiLearn.cs`
- `src/managed/Nota.App/MidiLearnOverlay.cs`
- `src/managed/Nota.App/MidiLearnService.cs`
- `src/managed/Nota.App/MidiMapView.cs`
- `src/managed/Nota.App/MidiRolesWindow.cs`
- `src/managed/Nota.App/MidiRoutesPanel.cs`
- `src/managed/Nota.App/OutputSetupAccess.cs`
- `src/managed/Nota.App/RecordInputPick.cs`

Review the listed historical paths and their successors, including related assets. Scope registry updates to these decisions in `tests/Nota.ArchitectureTests/Inventory/input.tsv`. Reconcile renames against the live tree.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
