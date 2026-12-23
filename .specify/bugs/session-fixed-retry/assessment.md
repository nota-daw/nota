<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Bug Assessment: Fixed-length Session retry

- **Slug**: session-fixed-retry
- **Created**: 2026-12-20
- **Source**: https://github.com/nota-daw/nota/issues/678
- **Verdict**: valid
- **Severity**: high

## Report

Discarding a take midway through a bar can leave an empty playing clip at the next bar.

## Symptom

The retried MIDI take should record for its full length from its own launch.

## Reproduction

Set launch and recording to one bar. Record from beat 4, retry around beat 6 and inspect beats 8 through 12.

## Suspected Code Paths

EngineSessionScenes.cpp reads playedBeats while SessionPlayer.cpp consumes the new launch.

## Root Cause Hypothesis

The old and new attempts share a slot number. The outgoing player can reach the fixed length before the new launch resets its clock. Confidence is high.

## Proposed Remediation

Read the MIDI clock only after the launch has applied. Cover global and slot lengths in SlotTakeLengthTests.cs, including the wait and the last part of the new bar.

## Risks & Considerations

A poll may overlap launch consumption. Preserve independent lane lengths and audio capture.

## Open Questions

None.
