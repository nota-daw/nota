<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Bug Fix: Undo resets Drum Rack pad settings to their macro values

- **Slug**: issue-1378
- **Fixed**: 2026-12-22
- **Assessment**: [assessment](assessment.md)
- **Status**: applied

## Summary

Undo and Redo re-applied every macro of every rack, so a value set by hand on a mapped target
went back to where its macro put it. A chain device now remembers the value a macro last gave
each of its parameters (`MacroTargets`). Undo and Redo set a target only where the restored
rack's macro asks for a different value than that one.

The first version compared the outgoing and restored racks instead. Review of the pull request
found that it lost the value when one undo group changed a mapping range and then deleted the
chain, and that it walked the graph once per rack.

## Changes

| File | Change |
| --- | --- |
| `RackCore.h`, `RackCore.cpp` | `reapplyMacros` replaced by `restoreMacroTargets()`; every commit binds its mappings to their targets |
| `MacroTargets.h`, `MacroTargets.cpp`, `Device.h`, `Instrument.h`, `MidiDevice.h` | The value a macro last gave each parameter, kept by the device |
| `RackState.cpp` | `applyMacro` split so one mapping can be applied on its own |
| `EngineHistory.cpp`, `EngineRuntime.h` | Undo and Redo walk the restored racks once |
| `EngineTakeRetry.cpp` | Macro re-apply removed: a retry never swaps a rack |
| `CHANGELOG.md` | Fixed entry |

## Tests Added or Updated

`tests/Nota.SmokeTest/RackMacroUndoTests.cs`, part of `--racks` and the full smoke run:
Undo and Redo of a MIDI take, a rack on another track, Retry, a nested Drum Rack, an Audio
Effect Rack, a MIDI Effect Rack, a pad rename and a factory kit. Two more checks pin what must
not change: undoing a mapping range edit or a step before a macro move still moves the target.
Two checks cover one undo group that changes a range and then deletes the chain or removes the
mapping; both fail on the first version (0.45 instead of 0.20).

## Local Verification

Windows 10, MSVC Release build, 4 cores, 8 GB RAM.

- The new section on the engine without the fix: 9 of 11 checks fail. With the fix all 11 pass.
- `--racks`, `--device-copy`, scanner self-test, scan checks, 320 unit tests and the 23 headless
  UI checks: pass.
- Native tests: 91 of 92 pass. `Fusion: SC-005` misses its time budget with and without the fix.
- Full smoke test: runs out of memory on this machine while loading every factory kit, with and
  without the fix. A temporary local variant that gives each kit its own engine ran to the end:
  9341 checks pass; the failures are all timing budgets (Fusion render time, scripting listeners,
  controller render cost, VST3 render pool, overload). Each of those budgets was also missed on
  the engine without the fix.

## Deviations from Assessment

- Pad volume, pan, tune and decay are never re-applied. Each rack fork has its own copy, so the
  restored rack already holds the right values.
- A target that only the restored rack maps (undoing a mapping removal) is left alone. Removing
  a mapping does not change the value, so undoing the removal should not either.
- Undo compares with the value a macro last wrote, not with the outgoing rack: the group may have
  dropped the mapping, chain or rack that wrote it.
- Take retry needed no comparison; the call was removed.

## Follow-ups

- Direct pad edits still push no undo step, so undoing an *earlier rack edit* brings back that
  rack's older pad volume, pan, tune and decay. Described in the assessment; not fixed here.
