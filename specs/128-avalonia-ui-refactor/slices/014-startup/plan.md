# Plan · Keep startup and shutdown ownership explicit

**Prerequisites** — [005](../005-detail/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Inject feature factories at composition and retain one engine lifetime. Separate update and restart decisions from dialog display. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

## Review boundary

- `src/managed/Nota.App/App.axaml.cs`
- `src/managed/Nota.App/AboutWindow.cs`
- `src/managed/Nota.App/App.axaml`
- `src/managed/Nota.App/AppInfo.cs`
- `src/managed/Nota.App/AppRestart.cs`
- `src/managed/Nota.App/AppUpdates.cs`
- `src/managed/Nota.App/Changelog.cs`
- `src/managed/Nota.App/ImeLogNoiseFilter.cs`
- `src/managed/Nota.App/MainWindow.Updates.cs`
- `src/managed/Nota.App/NotaDocs.cs`
- `src/managed/Nota.App/Program.cs`
- `src/managed/Nota.App/SplashWindow.cs`
- `src/managed/Nota.App/WhatsNewWindow.cs`

Review the listed historical paths and their successors, including related assets. Scope registry updates to these decisions in `tests/Nota.ArchitectureTests/Inventory/shell.tsv`. Reconcile renames against the live tree.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
