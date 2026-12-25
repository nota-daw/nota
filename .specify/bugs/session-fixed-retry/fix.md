<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Bug Fix: Fixed-length Session retry

- **Slug**: session-fixed-retry
- **Fixed**: 2026-12-20
- **Assessment**: [assessment](assessment.md)
- **Status**: applied

## Summary

Read the playing clock only after the queued launch has applied. Publish the reset within the existing launch sequence so a concurrent poll can defer its decision.

## Changes

| Session source | Change |
| --- | --- |
| SessionPlayer.cpp and SessionPlayer.h | Read a stable clock for the requested scene |
| EngineSessionScenes.cpp | Use it for reported progress and per-lane completion |

## Tests Added or Updated

SlotTakeLengthTests.cs checks pending progress, recording through the final beat, clip length and recorded MIDI for both global and per-slot lengths.

## Local Verification

The initial regression checks failed on 04980ec35. The extended smoke suite passed with `--slot-take-length` on macOS arm64.

## Deviations from Assessment

None.

## Follow-ups

Check other platforms in CI.
