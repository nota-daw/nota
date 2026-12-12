# Plan · Preserve numeric input and gesture boundaries

**Prerequisites** — [007](../007-appearance/spec.md), [008](../008-tabs/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Separate value conversion from pointer capture. Share equivalent commit and cancel semantics without changing units. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

## Review boundary

- `src/managed/Nota.App/Controls/Knob.cs`
- `src/managed/Nota.App/Controls/DeviceFaders.cs`
- `src/managed/Nota.App/Controls/DragNumber.cs`
- `src/managed/Nota.App/Controls/IValueEntryHost.cs`
- `src/managed/Nota.App/Controls/MeterFader.cs`
- `src/managed/Nota.App/Controls/MiniFader.cs`
- `src/managed/Nota.App/Controls/PanBar.cs`
- `src/managed/Nota.App/Controls/PanKnob.cs`
- `src/managed/Nota.App/Controls/PerformWheel.cs`
- `src/managed/Nota.App/Controls/PlatformPointerLock.cs`
- `src/managed/Nota.App/Controls/RangeSliderTrack.cs`
- `src/managed/Nota.App/Controls/SliderTrack.cs`
- `src/managed/Nota.App/Controls/VFader.cs`
- `src/managed/Nota.App/Controls/ValueBar.cs`
- `src/managed/Nota.App/Controls/ValueEntry.Params.cs`
- `src/managed/Nota.App/Controls/ValueEntry.cs`
- `src/managed/Nota.App/Controls/ValueText.cs`

Review the listed historical paths and their successors, including related assets. Scope registry updates to these decisions in `tests/Nota.ArchitectureTests/Inventory/shared.tsv`. Reconcile renames against the live tree.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
