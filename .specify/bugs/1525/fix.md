<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Bug fix for bypass and track delay compensation

- Slug 1525
- Fixed 2027-01-01
- [Assessment](./assessment.md)
- Status applied

## Summary

The renderer skips bypassed inserts. Delay compensation now uses the same
set of active devices. Turning an insert on or off updates the other tracks
without waiting for a structural edit.

## Changes

| File | Change | Notes |
| --- | --- | --- |
| `EngineDeviceSidechain.cpp` | Update the track sum and the bypass setter | Ignore repeated writes. Recompute on a latency-bearing switch. |
| `EngineRouting.cpp` | Exclude a bypassed instrument at a merge | Keep the instrument and effect parts consistent with the sum. |
| `RackState.cpp`, `EngineRackControls.cpp` | Exclude bypassed chain effects and reset changed delays | Instrument and Drum Racks share this calculation. |
| `Device.h`, `Instrument.h`, `Compressor.h`, `Compressor.cpp` | Signal a resume to the compressor | Only the render thread clears the existing look-ahead buffer. |
| `RackCore.h`, `RackDevice.h`, `RackInstrument.h`, `RackDevice.cpp` | Forward the reset to children and compensation lines | A parent can resume without changing a child switch. |
| `HybridBufferController.h`, `HybridBufferController.cpp` | Fence read-ahead workers during the switch | Prevent a discarded block from consuming the reset. |
| `nota_engine.h`, `CHANGELOG.md` | Describe the corrected timing | No change to the C API signature or project format. |

## Tests added or updated

- `DeviceRemoveUndoTests.cs` measures another track's onset and checks rack
  switches, undo and redo of removal, duplication and reopening.
- `GlobalRoutingTests.cs` checks cancellation across a routed chain and
  toggles a compressor during playback with and without an inverted input.
- `AraTests.cs` uses the reported track latency for a bypassed plug-in.

## Local verification

See [test results](./test.md) for the Windows build and offline renders.

## Deviations from assessment

Resetting the compensation lines alone left old audio in the compressor.
At 48 kHz, the first 240 frames after re-enabling a 5 ms look-ahead had a
peak of 0.07999 against an inverted reference. The rest cancelled exactly.
The same probe reproduced the leak when switching a rack that mixed the
compressor with its dry input. The compressor and rack now refill their
lines when processing resumes. Reset requests do not allocate or modify
audio buffers on the message thread.

## Follow-ups

Changing a delay while playing can produce a brief discontinuity. The
reset covers the compressor look-ahead and rack compensation buffers.
Other built-in devices and third-party plug-ins keep their own history.
