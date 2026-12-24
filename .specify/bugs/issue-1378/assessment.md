<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Bug Assessment: Undo resets Drum Rack pad settings to their macro values

- **Slug**: issue-1378
- **Created**: 2026-12-22
- **Source**: https://github.com/nota-daw/nota/issues/1378 (host: `github.com`, policy: allowlisted)
- **Verdict**: valid
- **Severity**: high

## Report

"Undoing a MIDI recording with Ctrl+Z also resets drum instrument volume and ADSR settings":

> Everytime I use Ctrl+z even for undo some midi records, it will also reset the drum
> instrument setting (vol, asdr, etc)

The issue does not name the instrument, the Nota version or the operating system.

## Symptom

Undoing a MIDI take removes the take, but also moves Drum Rack pad settings that a rack macro
drives back to the macro's value. Undo should leave settings the take did not change alone.

## Reproduction

Reproduced through the C ABI with a real armed take, rendered offline, on a Windows build whose
undo and rack code is identical to `origin/develop`.

1. Add a Drum Rack with one pad. Map macros to the pad's volume, its decay and its
   instrument's Env Attack.
2. Set those three directly on the pad: 0.37, 0.41, 0.77.
3. Record a MIDI take and stop. The values are unchanged.
4. Undo once.

| Case | Before undo (vol / decay / attack) | After undoing the take |
|---|---|---|
| Mapped to macros | 0.37 / 0.41 / 0.77 | **1.00 / 1.00 / 0.20** |
| No macros | 0.37 / 0.41 / 0.77 | 0.37 / 0.41 / 0.77 |
| 19 built-in instrument kinds directly on a track, Nota Rhythm included | all parameters 0.37 | unchanged |

Factory kits map macros to pad Tune and Decay, and to some pad effects (`KitMacros.cs`), so
by code reading they are exposed without any mapping by the user. They do **not** map pad volume.
Not run in the app or with a factory kit.

## Suspected Code Paths

Paths are under `src/native/nota.engine/modules/`, lines as of `origin/develop` on 2026-12-22.

- `engine/src/core/EngineHistory.cpp:113` (`undo`) and `:204` (`redo`): call
  `reapplyRackMacros()` after every graph step, whatever the step changed.
- `engine/src/core/EngineHistory.cpp:167`: walks every rack on every track, not only the
  track the step touched.
- `devices/src/racks/RackCore.cpp:332` and `RackState.cpp:371` (`applyMacro`): overwrite each
  mapped target with the value computed from the macro.
- `engine/src/recording/EngineTakeRetry.cpp:207`: the same unconditional call on take retry.
- `devices/src/racks/RackCore.cpp:124` (`forkFrom`): copies pad controls per fork; see the
  related defect below.

## Root Cause Hypothesis

Confidence: **high** for the mechanism, **medium** that it is all the reporter saw.

Graph snapshots share instrument objects, so undoing a take does not itself change a rack.
A rack edit forks the rack while its children stay shared, so undoing a *rack* edit has to push
the restored mappings into those children. That is why `reapplyRackMacros()` exists
(added in #331, specs/040). It runs on every graph undo, though, including steps that did not
touch a rack. A direct pad edit does not move the macro, so the macro still holds the old value
and overwrites the edit.

### Related defect, also reproduced

Direct pad and chain edits (volume, decay, chain instrument parameters) push no undo step.
Volume and decay are stored per rack fork. Undoing an earlier rack edit therefore brings back
the old ones: rename a pad, set volume 0.37 → 0.61 and decay 0.41 → 0.52, record, undo twice.
The first undo is correct; the second undoes the rename and also returns 0.37 / 0.41.

This may explain the reported volume reset if the user mapped no macro to volume. It is not
caused by undoing the take itself.

## Proposed Remediation

**Preferred**: re-apply macros only for racks the step actually swapped. Compare the outgoing
and restored graphs. If a track holds the same rack object in both, skip it. If the rack differs,
re-apply only the macros whose value or mappings differ between the two racks, nested racks
included. Use the same rule for undo, redo and take retry.

**Alternatives**:

- Skip only when the rack object is the same. Smaller and fixes the reported take, but undoing
  a pad rename would still overwrite direct edits on mapped targets.
- Remove the re-apply. Not viable: undoing a mapping edit would leave shared children wrong,
  and `RackClipboardTests` covers that behaviour.

**Files likely to change**:

- `engine/src/core/EngineHistory.cpp`, `engine/src/core/EngineRuntime.h`
- `engine/src/recording/EngineTakeRetry.cpp`
- `devices/include/nota/devices/racks/RackCore.h`, `devices/src/racks/RackCore.cpp`
- `tests/Nota.SmokeTest/` (a Drum Rack undo test) and `CHANGELOG.md`

**Tests to add or update**:

- Mapped volume, decay and attack edited on the pad survive undo and redo of a MIDI take.
- The same for a rack on another track, a nested Drum Rack, an Audio Effect Rack and a MIDI
  Effect Rack, and for take retry.
- Undoing a mapping range edit still restores the target (existing `RackClipboardTests`).
- Loading a factory kit, changing a pad's Decay, then undoing a take keeps the Decay.

## Risks & Considerations

- Undo has an allocation and performance gate (`edit-warp-split`): the comparison must not
  allocate per track.
- Shared chain children keep values from a newer mapping, so the comparison must cover value,
  target, range and curve, and handle added or removed mappings.
- No C ABI or project-file change is needed.
- For the related defect, simply carrying live pad controls across undo would break the tested
  "checkpoint, then edit in place" behaviour. Recording pad edits as undo steps is safer, but
  is a larger behaviour change.

## Open Questions

- [NEEDS CLARIFICATION: which instrument and kit the reporter used, and whether volume was mapped to a macro.]
- [NEEDS CLARIFICATION: whether undo steps for direct pad edits belong in #1378 or in a separate issue.]
