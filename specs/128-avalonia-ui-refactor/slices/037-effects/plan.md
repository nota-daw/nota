# Plan · Separate effect layouts from parameter refresh

**Prerequisites** — [008](../008-tabs/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Review effect body lifetimes after tab migration. Separate equivalent updates from effect-specific extras. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

## Review boundary

- `src/managed/Nota.App/DeviceCards/Bodies/AutoFilterDeviceBody.cs`
- `src/managed/Nota.App/DeviceCards/Bodies/AutoPanDeviceBody.cs`
- `src/managed/Nota.App/DeviceCards/Bodies/AutoShiftDeviceBody.cs`
- `src/managed/Nota.App/DeviceCards/Bodies/BeatRepeatDeviceBody.cs`
- `src/managed/Nota.App/DeviceCards/Bodies/ChamberDeviceBody.cs`
- `src/managed/Nota.App/DeviceCards/Bodies/ChorusDeviceBody.cs`
- `src/managed/Nota.App/DeviceCards/Bodies/ColorDeviceBody.cs`
- `src/managed/Nota.App/DeviceCards/Bodies/CrushDeviceBody.cs`
- `src/managed/Nota.App/DeviceCards/Bodies/DelayDeviceBody.cs`
- `src/managed/Nota.App/DeviceCards/Bodies/FlangerDeviceBody.cs`
- `src/managed/Nota.App/DeviceCards/Bodies/ForgeDeviceBody.cs`
- `src/managed/Nota.App/DeviceCards/Bodies/GenericParamDeviceBody.cs`
- `src/managed/Nota.App/DeviceCards/Bodies/PhaserDeviceBody.cs`
- `src/managed/Nota.App/DeviceCards/Bodies/PrismDeviceBody.cs`
- `src/managed/Nota.App/DeviceCards/Bodies/ReverbDeviceBody.cs`
- `src/managed/Nota.App/DeviceCards/Bodies/StrataDeviceBody.cs`
- `src/managed/Nota.App/DeviceCards/Bodies/UtilityDeviceBody.cs`
- `src/managed/Nota.App/DeviceCards/Bodies/VocoderDeviceBody.cs`
- `src/managed/Nota.App/DeviceCards/IDeviceBody.cs`

Review the listed historical paths and their successors, including related assets. Scope registry updates to these decisions in `tests/Nota.ArchitectureTests/Inventory/devices.tsv`. Reconcile renames against the live tree.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
