# Plan · Keep appearance and graphics lifecycle distinct

**Prerequisites** — [007](../007-appearance/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Separate preview from saved theme selection. Distinguish restart-only choices from live display changes. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

## Review boundary

- `src/managed/Nota.App/PreferencesWindow.Skins.cs`
- `src/managed/Nota.App/GraphicsAdapters.cs`
- `src/managed/Nota.App/GraphicsInUse.cs`
- `src/managed/Nota.App/GraphicsStartup.cs`
- `src/managed/Nota.App/PreferencesWindow.Accent.cs`
- `src/managed/Nota.App/PreferencesWindow.Graphics.cs`
- `src/managed/Nota.App/PreferencesWindow.Models.cs`
- `src/managed/Nota.App/PreferencesWindow.ThemeRegistry.cs`
- `src/managed/Nota.App/PreferencesWindow.cs`
- `src/managed/Nota.Presentation/ViewModels/SettingsViewModel.cs`

Review the listed historical paths and their successors, including related assets. Scope registry updates to these decisions in `tests/Nota.ArchitectureTests/Inventory/preferences.tsv`. Reconcile renames against the live tree.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
