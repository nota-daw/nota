# Plan · Keep shared control semantics and localization stable

**Prerequisites** — [007](../007-appearance/spec.md), [008](../008-tabs/spec.md), [060](../060-themes/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Consolidate equivalent state transitions. Verify localization lookup and fallback in controls. Keep batched changes independent of drawing. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

## Review boundary

- `src/managed/Nota.App/Controls/ToggleSwitch.cs`
- `src/managed/Nota.App/AudioMath.cs`
- `src/managed/Nota.App/AvaloniaPeriodicTimer.cs`
- `src/managed/Nota.App/Controls/BrandMark.cs`
- `src/managed/Nota.App/Controls/ColourPicker.cs`
- `src/managed/Nota.App/Controls/ControlExtensions.cs`
- `src/managed/Nota.App/Controls/Glyph.cs`
- `src/managed/Nota.App/Controls/Inactive.cs`
- `src/managed/Nota.App/Controls/KeyPicker.cs`
- `src/managed/Nota.App/Controls/NaBadge.cs`
- `src/managed/Nota.App/Controls/ParamPickerPanel.cs`
- `src/managed/Nota.App/Controls/PluginPreviewBackdrop.cs`
- `src/managed/Nota.App/Controls/RuleSection.cs`
- `src/managed/Nota.App/Controls/SearchField.cs`
- `src/managed/Nota.App/Controls/SwitchTrack.cs`
- `src/managed/Nota.App/Controls/ThinScrollBar.cs`
- `src/managed/Nota.App/Converters/ToolbarSideToAlignmentConverter.cs`
- `src/managed/Nota.App/TExtension.cs`
- `src/managed/Nota.App/TrackNames.cs`
- `src/managed/Nota.Presentation/ViewModels/BulkObservableCollection.cs`

Review the listed historical paths and their successors, including related assets. Scope registry updates to these decisions in `tests/Nota.ArchitectureTests/Inventory/shared.tsv`. Reconcile renames against the live tree.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
