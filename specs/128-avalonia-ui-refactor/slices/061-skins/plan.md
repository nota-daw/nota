# Plan · Keep skin and theme preview separate from persistence

**Prerequisites** — [007](../007-appearance/spec.md), [008](../008-tabs/spec.md), [060](../060-themes/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Isolate preview lifetime from settings writes. Keep registry access separate from presentation. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

## Review boundary

- `src/managed/Nota.App/Skins/SkinPreviewRenderer.cs`
- `src/managed/Nota.App/Skins/SampleScene.cs`
- `src/managed/Nota.App/Theme/GitHubThemeRegistry.Connection.cs`
- `src/managed/Nota.App/Theme/GitHubThemeRegistry.Submission.cs`
- `src/managed/Nota.App/Theme/GitHubThemeRegistry.cs`
- `src/managed/Nota.App/Theme/NotaSkin.cs`
- `src/managed/Nota.App/Theme/SplashArt/SplashArtView.cs`
- `src/managed/Nota.App/Theme/SplashArt/SplashScene.cs`

Review the listed historical paths and their successors, including related assets. Scope registry updates to these decisions in `tests/Nota.ArchitectureTests/Inventory/shared.tsv`. Reconcile renames against the live tree.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
