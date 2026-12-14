# Plan · Bind step edits to the active target

**Prerequisites** — [009](../009-group-move/spec.md), [010](../010-stretch/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Isolate row and target selection. Reuse the existing step edit decisions. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

## Review boundary

- `src/managed/Nota.App/Pattern/PatternView.cs`
- `src/managed/Nota.App/Pattern/PatternLane.cs`
- `src/managed/Nota.App/Pattern/PatternRowHeader.cs`
- `src/managed/Nota.App/Pattern/PatternView.Header.cs`
- `src/managed/Nota.Presentation/Pattern/PatternNoteEdits.cs`
- `src/managed/Nota.Presentation/Pattern/PatternRow.cs`
- `src/managed/Nota.Presentation/Pattern/PatternRowStore.cs`
- `src/managed/Nota.Presentation/Pattern/ResolutionDetector.cs`
- `src/managed/Nota.Presentation/Pattern/StepResolution.cs`

Review the listed historical paths and their successors, including related assets. Scope registry updates to these decisions in `tests/Nota.ArchitectureTests/Inventory/clip.tsv`. Reconcile renames against the live tree.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
