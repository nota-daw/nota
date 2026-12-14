# Plan · Keep Appearance preferences synchronized

**Prerequisites** — [005](../005-detail/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Use one Appearance section owner, read persisted values on attach and dispose the subscription on detach. Keep platform capability checks in the view. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

## Review boundary

- `tests/Nota.UnitTests/Preferences/AppearanceTests.cs`
- `src/managed/Nota.Presentation/Preferences/AppearanceViewModel.cs`
- `src/managed/Nota.App/PreferencesWindow.cs`
- `src/managed/Nota.App/Features/Preferences/AppearanceSection.cs`
- `src/managed/Nota.App/MainWindow.Menu.cs`
- `src/managed/Nota.App/MainWindow.Commands.cs`
- `src/managed/Nota.App/MainWindow.Downloads.cs`
- `src/managed/Nota.App/MainWindow.Welcome.cs`
- `src/managed/Nota.App/Skins/SkinPreviewRenderer.cs`
- `src/managed/Nota.Presentation/ViewModels/SettingsViewModel.cs`

Use the source and test touch points in the local task list. Do not verify unrelated areas.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
