# Plan · Preserve transport timing and audio-device status

**Prerequisites** — [005](../005-detail/spec.md), [012](../012-bindings/spec.md), [018](../018-render/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Separate playback state from audio device and display projections. Keep display frames separate from the 33 ms clock and test suspension with fake timers. Release obsolete preview state at recording end. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

**Required trace** — playback, record preview, focus changes and export suspension. Record per-run p50/p95/p99, allocations, dropout delta and applicable lifecycle counters using [the matched protocol](../../quickstart.md#performance-comparison). Investigate >10% p95 regression in two of three pairs, repeated tail spikes or any new dropout. Reject unexplained sustained changes.

## Review boundary

- `tests/Nota.SmokeTest/Program.cs`
- `tests/Nota.SmokeTest/TransportPlaybackChecks.cs`

Also coordinate device and autosave decisions in `src/managed/Nota.Presentation/ViewModels/MainWindowViewModel.cs` with package 012. That package retains primary review ownership of the shared path.

- `src/managed/Nota.Presentation/ViewModels/TransportViewModel.cs`
- `src/managed/Nota.App/CueKey.cs`
- `src/managed/Nota.App/MainWindow.AudioFormat.cs`
- `src/managed/Nota.App/MainWindow.Metronome.cs`
- `src/managed/Nota.App/MainWindow.Playhead.cs`
- `src/managed/Nota.App/MainWindow.TransportFit.cs`
- `src/managed/Nota.App/MainWindow.TransportOverflow.cs`
- `src/managed/Nota.App/RecordPreview.cs`
- `src/managed/Nota.Presentation/ToolbarOverflow.cs`
- `src/managed/Nota.Presentation/ViewModels/AudioFormatStatus.cs`
- `src/managed/Nota.Presentation/ViewModels/DropoutCounter.cs`
- `src/managed/Nota.Presentation/ViewModels/TransportDisplayPosition.cs`

Review the listed historical paths and their successors, including related assets. Scope registry updates to these decisions in `tests/Nota.ArchitectureTests/Inventory/transport.tsv`. Reconcile renames against the live tree.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
