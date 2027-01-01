<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Bypass and track delay compensation

- Slug 1525
- Created 2027-01-01
- Source [Plugin delay compensation still counts bypassed devices](https://github.com/nota-daw/nota/issues/1525)
- Verdict valid
- Severity high. Parallel tracks can lose phase alignment in a mix.

## Report and symptom

The report says "the other tracks are still delayed to match it". Bypassing a
look-ahead effect removes its audio delay but can leave the other tracks late.

## Reproduction

1. Play two aligned tracks. Put a compressor with 10 ms of look-ahead on one.
2. Bypass it. Compare the other track's onset with the onset after removing it.
3. Enable it again. The original compensation should return.

## Suspected code paths and cause

Confidence is high. In the engine module, `render/RenderGraphExecutor.cpp`
skips bypassed effects, but `devices/EngineDeviceSidechain.cpp` sums every
device latency and changes only the bypass flag. `routing/EngineRouting.cpp`
also counts the instrument separately when splitting latency before and
after a bus merge. In the devices module, `racks/RackState.cpp` includes
bypassed effects in the maximum chain latency for an instrument rack.

## Proposed remediation

Exclude bypassed devices when calculating active latency. Refresh compensation
on the message thread when a latency-bearing device switches state. Preserve
printed latency on frozen tracks, leave MIDI effects alone and keep the
existing delay update policy. No changes to the render loop or file format.

## Validation

Extend `DeviceRemoveUndoTests.cs` and `GlobalRoutingTests.cs`. Check the
other track's onset, state after removal and undo/redo, a duplicate, a
reopened project and a routed cancellation test. Watch for an unintended
change to active effects or a negative delay at a merge.
