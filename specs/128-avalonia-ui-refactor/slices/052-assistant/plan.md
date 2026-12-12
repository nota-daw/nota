# Plan · Keep confirmation and request state independent

**Prerequisites** — [005](../005-detail/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Separate request and confirmation state from display. Cancel obsolete highlights when a request ends. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

## Review boundary

- `src/managed/Nota.App/Assistant/AssistantView.cs`
- `src/managed/Nota.App/Assistant/AssistantTools.cs`
- `src/managed/Nota.App/Assistant/ConfirmationCard.cs`
- `src/managed/Nota.App/Assistant/HighlightAdorner.cs`
- `src/managed/Nota.App/Assistant/MarkdownPipeline.cs`
- `src/managed/Nota.App/Assistant/MarkdownView.cs`
- `src/managed/Nota.App/Assistant/ShowMeController.cs`
- `src/managed/Nota.App/Assistant/ToolStepView.cs`
- `src/managed/Nota.App/MainWindow.Assistant.cs`
- `src/managed/Nota.App/MainWindow.ShowMe.cs`
- `src/managed/Nota.Presentation/Assistant/AnchorRegistry.cs`
- `src/managed/Nota.Presentation/Assistant/DeviceSlugs.cs`

Review the listed historical paths and their successors, including related assets. Scope registry updates to these decisions in `tests/Nota.ArchitectureTests/Inventory/integrations.tsv`. Reconcile renames against the live tree.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
