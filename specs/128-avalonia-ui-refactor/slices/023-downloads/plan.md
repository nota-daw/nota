# Plan · Keep scans and downloads scoped to their owner

**Prerequisites** — [007](../007-appearance/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Isolate scan ownership. Route progress and cancellation independently from sample folder changes. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

## Review boundary

- `src/managed/Nota.App/PreferencesWindow.Plugins.cs`
- `src/managed/Nota.App/DownloadJobs.cs`
- `src/managed/Nota.App/LanguageDownloads.cs`
- `src/managed/Nota.App/MainWindow.Downloads.cs`
- `src/managed/Nota.App/PluginScan.cs`
- `src/managed/Nota.App/PreferencesWindow.Downloads.cs`
- `src/managed/Nota.App/PreferencesWindow.PluginManagement.cs`
- `src/managed/Nota.App/PreferencesWindow.SampleFolders.cs`
- `src/managed/Nota.App/PreferencesWindow.Samples.cs`
- `src/managed/Nota.App/PreferencesWindow.Store.cs`
- `src/managed/Nota.App/PreferencesWindow.Updates.cs`

Review the listed historical paths and their successors, including related assets. Scope registry updates to these decisions in `tests/Nota.ArchitectureTests/Inventory/preferences.tsv`. Reconcile renames against the live tree.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
