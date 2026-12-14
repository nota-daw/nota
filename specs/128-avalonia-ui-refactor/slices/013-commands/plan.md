# Plan · Route menu and palette commands once

**Prerequisites** — [005](../005-detail/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Centralize eligibility for commands shared with the palette. Keep focus and platform menus in their respective views. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

## Review boundary

- `src/managed/Nota.App/MainWindow.Commands.cs`
- `src/managed/Nota.App/CommandPaletteView.cs`
- `src/managed/Nota.App/Commands.cs`
- `src/managed/Nota.App/LocateMenu.cs`
- `src/managed/Nota.App/MacAppMenu.cs`
- `src/managed/Nota.App/MainWindow.Menu.cs`
- `src/managed/Nota.App/MainWindow.MenuButton.cs`
- `src/managed/Nota.App/MainWindow.MenuKeys.cs`
- `src/managed/Nota.App/MainWindow.Palette.cs`
- `src/managed/Nota.App/MenuItemsPanel.cs`
- `src/managed/Nota.App/MenuMirror.cs`
- `src/managed/Nota.Presentation/PaletteProviders.cs`

Review the listed historical paths and their successors, including related assets. Scope registry updates to these decisions in `tests/Nota.ArchitectureTests/Inventory/shell.tsv`. Reconcile renames against the live tree.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
