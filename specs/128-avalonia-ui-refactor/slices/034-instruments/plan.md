# Plan · Keep instrument factories and bindings independent

**Prerequisites** — [008](../008-tabs/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Check per-kind registration and generic fallback. Separate programmatic tab selection from body construction. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

## Review boundary

- `src/managed/Nota.App/DeviceCards/InstrumentCardFactory.cs`
- `src/managed/Nota.App/DeviceCards/EnvPanel.cs`
- `src/managed/Nota.App/DeviceCards/IInstrumentCard.cs`
- `src/managed/Nota.App/DeviceCards/InstrumentControls.cs`
- `src/managed/Nota.App/DeviceCards/Instruments/ConsortInstrumentCard.cs`
- `src/managed/Nota.App/DeviceCards/Instruments/ExternalMidiInstrumentCard.cs`
- `src/managed/Nota.App/DeviceCards/Instruments/FluxInstrumentCard.cs`
- `src/managed/Nota.App/DeviceCards/Instruments/GenericInstrumentCard.cs`
- `src/managed/Nota.App/DeviceCards/Instruments/KeysInstrumentCard.cs`
- `src/managed/Nota.App/DeviceCards/Instruments/MonolithInstrumentCard.cs`
- `src/managed/Nota.App/DeviceCards/Instruments/OperatorInstrumentCard.cs`
- `src/managed/Nota.App/DeviceCards/Instruments/PendulumInstrumentCard.cs`
- `src/managed/Nota.App/DeviceCards/Instruments/PentadInstrumentCard.cs`
- `src/managed/Nota.App/DeviceCards/Instruments/PhysicalInstrumentCard.cs`
- `src/managed/Nota.App/DeviceCards/Instruments/RhythmInstrumentCard.cs`
- `src/managed/Nota.App/DeviceCards/Instruments/SynthInstrumentCard.cs`
- `src/managed/Nota.App/DeviceCards/Instruments/VoltInstrumentCard.cs`

Review the listed historical paths and their successors, including related assets. Scope registry updates to these decisions in `tests/Nota.ArchitectureTests/Inventory/devices.tsv`. Reconcile renames against the live tree.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
