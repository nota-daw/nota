<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Bug Assessment: Arrangement automation render timing

- **Slug** `issue-1206` from the approved issue in this session
- **Created** 2026-12-05
- **Source** [nota-daw/nota#1206](https://github.com/nota-daw/nota/issues/1206)
- **Verdict** Valid
- **Severity** High

## Report

A held Aurora note bends during arrangement playback. Freeze and export hold the pitch for roughly 171 ms at 48 kHz, then jump. Track and master mix controls and Utility Gain also showed block-size dependence in separate checks.

## Reproduction

1. Hold an Aurora A4 at 120 BPM. Use a single oscillator and disable internal effects and modulation.
2. Select ±12 semitones of bend range and draw a linear automation lane for Aurora's Pitch Bend from the center to maximum over one beat.
3. Compare 512-frame device rendering with 8192-frame offline rendering and the resulting frozen track. At 48 kHz the offline paths held 440 Hz for the first 8192 frames. At 512 frames both offline paths matched the device render.

## Suspected Code Paths

- `EngineAutomation.cpp` publishes the lane at the start of the graph segment.
- `RenderMidiAndSynth.cpp` and `RenderHelpers.h` dispatch MIDI and render audio at offsets within the current segment.
- `WavetableSynth.cpp` uses a single Bend multiplier from its parameter snapshot.
- `AudioExporter.cs` and `TrackFreezer.cs` submit 8192 frames per offline call.

## Root Cause Hypothesis

High confidence. Applying a single value at a scalar endpoint makes the buffer partition part of the arrangement sound. Offline render and Freeze give that value a longer lifetime than playback.

## Proposed Remediation

Use the approved staged rollout. The first implementation adds an allocation-free render-time curve reader and gives Aurora's Pitch Bend sample positions from Transport, including when MIDI splits an instrument render. Keep parameter state and the existing behavior for touch overrides and CV destinations. Compare device rendering, offline rendering and frozen playback with a deterministic Aurora fixture. Use the same render-time curve reader at subsequent endpoints.

**Files likely to change**

- DSP automation types and the instrument render contract
- Engine instrument rendering and MIDI render dispatch
- Aurora instrument DSP
- C ABI smoke test registration and regression fixtures
- Change log and bug workflow reports

**Tests to add or update**

- A continuous and curved sweep at 44.1, 48 and 96 kHz across even, uneven and offline partitions
- Freeze capture and playback of the same sweep
- Authored step at a sample inside a block
- A seek into a moving lane with a tempo map, and a loop wrap

## Risks & Considerations

- Scope the clock and lane pointers to a live render snapshot.
- Preserve the no-automation path, bypasses, per-note MIDI expression and modulation precedence.
- Use the existing parallel voice implementation and check it against the serial renderer.
- The full issue includes mixer, other devices, nested racks and plug-in backends. Verify and report stages as they land.

## Open Questions

The performance and host capability matrix belongs to the later endpoint stages in #1206.
