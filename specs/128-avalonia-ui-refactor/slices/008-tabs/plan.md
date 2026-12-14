# Plan · Share tab selection between Ceiling and Auto Filter

**Prerequisites** — [005](../005-detail/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Share a narrow selector while each device owns its content, extras and refresh lifetime. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

## Review boundary

- `tests/Nota.UnitTests/Devices/DeviceTabsTests.cs`
- `src/managed/Nota.Presentation/Devices/DeviceTabs.cs`
- `src/managed/Nota.App/DeviceCards/DeviceTabFrame.cs`
- `src/managed/Nota.App/DeviceCards/Bodies/CeilingDeviceBody.cs`
- `src/managed/Nota.App/DeviceCards/Bodies/AutoFilterDeviceBody.cs`

Use the source and test touch points in the local task list. Do not verify unrelated areas.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
