# Plan · Preserve editor tool and reference selection

**Prerequisites** — [009](../009-group-move/spec.md), [010](../010-stretch/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Separate active clip state from the toolbar. Validate reference identity before publishing new content. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

## Review boundary

- `src/managed/Nota.App/ClipEditorView.cs`
- `src/managed/Nota.App/ClipEditor/PanelSections.cs`
- `src/managed/Nota.App/ClipEditor/RulerLabels.cs`
- `src/managed/Nota.App/ClipEditorKit.cs`
- `src/managed/Nota.App/ClipEditorView.References.cs`
- `src/managed/Nota.App/ClipGeometry.cs`
- `src/managed/Nota.App/ClipPanelPrefs.cs`
- `src/managed/Nota.App/ClipPropsView.cs`
- `src/managed/Nota.App/ClipSidePanel.cs`
- `src/managed/Nota.App/ClipStatusLine.cs`
- `src/managed/Nota.App/ClipToolKeys.cs`
- `src/managed/Nota.App/ClipToolPalette.cs`
- `src/managed/Nota.App/ClipToolPrefs.cs`
- `src/managed/Nota.App/ClipTransfer.cs`
- `src/managed/Nota.App/EditorGrids.cs`
- `src/managed/Nota.App/MainWindow.EditorKeys.cs`
- `src/managed/Nota.App/MidiToolsView.cs`

Review the listed historical paths and their successors, including related assets. Scope registry updates to these decisions in `tests/Nota.ArchitectureTests/Inventory/clip.tsv`. Reconcile renames against the live tree.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
