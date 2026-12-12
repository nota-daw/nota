# Plan · Preserve MIDI visualization boundaries

**Prerequisites** — [007](../007-appearance/spec.md), [008](../008-tabs/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Separate step projection and hover feedback. Preserve input and output scale endpoints. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

## Review boundary

- `src/managed/Nota.App/Controls/ArpGrid.cs`
- `src/managed/Nota.App/Controls/ChordKeysViz.cs`
- `src/managed/Nota.App/Controls/ChordShiftTrack.cs`
- `src/managed/Nota.App/Controls/GroupBandsLayer.cs`
- `src/managed/Nota.App/Controls/GroupTrayLayer.cs`
- `src/managed/Nota.App/Controls/LengthGateViz.cs`
- `src/managed/Nota.App/Controls/RackBars.cs`
- `src/managed/Nota.App/Controls/RandomOutputViz.cs`
- `src/managed/Nota.App/Controls/ScaleNoteMap.cs`
- `src/managed/Nota.App/Controls/VelocityHistoryViz.cs`
- `src/managed/Nota.App/Controls/VelocityTransferViz.cs`

Review the listed historical paths and their successors, including related assets. Scope registry updates to these decisions in `tests/Nota.ArchitectureTests/Inventory/shared.tsv`. Reconcile renames against the live tree.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
