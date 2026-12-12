# Plan · Preserve browser library filters and expansion

**Prerequisites** — [006](../006-search/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Give presets and sample tree filtering distinct owners and preserve batch publication. Separate summary refresh from selection. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

## Review boundary

- `src/managed/Nota.Presentation/ViewModels/BrowserViewModel.cs`
- `src/managed/Nota.App/BrowserView.Projects.cs`
- `src/managed/Nota.App/BrowserView.cs`
- `src/managed/Nota.App/MainWindow.Browser.cs`
- `src/managed/Nota.App/TagEditorWindow.cs`

Review the listed historical paths and their successors, including related assets. Scope registry updates to these decisions in `tests/Nota.ArchitectureTests/Inventory/browser.tsv`. Reconcile renames against the live tree.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
