<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Bug Assessment: Sustained notes cut after synth auto-sleep

- **Slug:** synth-auto-sleep-note-cut
- **Created:** 2026-12-04
- **Source:** [Approved issue #1176](https://github.com/nota-daw/nota/issues/1176), created from the demo17 report.
- **Verdict:** valid
- **Severity:** high. Arrangement playback loses audible notes on two built-in synths after silent passages.

## Reproduction

In demo17, roll from beat 0. The Consort bass should enter at beat 64 and instead stays silent until beat 76. A standalone Consort or Pentad track also reproduces the voice cut at 138 BPM, 44.1 kHz and 64 frames. Start a 16-beat note at beat 64 and play from beat 0.

## Root Cause

A late-block note-on splits instrument rendering into silent pre-note frames and active post-note frames. Consort and Pentad both skip the silent prefix while asleep and leave it out of their transport counters. At the next block, the instruments mistake the missing frames for a transport jump and clear the new voice. Debugger tracing showed Consort receiving the note and resetting voices in the next block. The regression dates to the early return introduced in `637f20e8` (#1107).

## Proposed Remediation

Advance both synths' transport frame counters for skipped sub-blocks in their respective `render` methods. Keep DSP asleep when it has no work, and keep the existing handling of real transport jumps. This is an audio-thread counter update without allocation, locking, or API changes.

Add smoke coverage using an isolated Arrangement track per synth, with a note-on placed in the last six frames of a 64-frame block after a long silent lead-in. Check that it sustains and produces audio on subsequent blocks, then receives the scheduled note-off.
