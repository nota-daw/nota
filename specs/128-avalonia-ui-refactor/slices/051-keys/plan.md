# Plan · Release held input on focus changes

**Prerequisites** — [005](../005-detail/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Isolate command eligibility from key capture. Handle held inputs and disconnect cleanup once. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

## Review boundary

- `src/managed/Nota.App/MainWindow.Input.cs`
- `src/managed/Nota.App/Input/KeyTokens.cs`
- `src/managed/Nota.App/Input/Keys.cs`
- `src/managed/Nota.App/Input/ShortcutAvaloniaExtensions.cs`
- `src/managed/Nota.App/MainWindow.Gamepad.cs`
- `src/managed/Nota.App/TrackArming.cs`
- `src/managed/Nota.App/WheelInput.cs`
- `src/managed/Nota.Presentation/TrackArm.cs`

Review the listed historical paths and their successors, including related assets. Scope registry updates to these decisions in `tests/Nota.ArchitectureTests/Inventory/input.tsv`. Reconcile renames against the live tree.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
