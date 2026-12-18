<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Bug assessment for track-input recording losing idle blocks

- Slug — `record-from-track-idle-skip`
- Created — 2026-12-18
- Source — [Nota issue #1325](https://github.com/nota-daw/nota/issues/1325)
- Source host — `github.com` (allowlisted)
- Verdict — valid
- Severity — medium. Recorded takes from a track input are shorter than the played time: every silent gap of an idle source instrument is dropped from the take, so every note after a gap lands early.

## Report and reproduction

Recording a MIDI instrument track into an audio track (audio track input set to the instrument track, armed) and letting the instrument go silent between notes produces a take that loses the silent time. Measured in the project attached to the issue (120 BPM, 48 kHz, 480-frame device blocks): a MIDI clip at beat 12 with notes at relative beats 0, 1, 2, 4, 5 recorded as onsets 0.00, 0.50, 0.98, 1.58, 2.06 s (expected 0.00, 0.50, 1.00, 2.00, 2.50 s). Between onsets the take held 24011, 23043, 28785, 23040 frames versus 24000, 24000, 48000, 24000 — missing ~960, ~19200 and ~960 frames, each matching the stretch of the gap where the source instrument was idle. The same happens with a second instrument and with an audio-free take layout; it is not plug-in specific.

Reproduced in the smoke test without any plug-in: `TrackInputRecordTests` (`--issue-1325`) records an eight-beat BassSynth clip with the same note pattern in 480-frame blocks, polling each block. On the unfixed tree the take length is 4.702 beats instead of 8 and every attack after a gap lands early, so the notes slide onto each other.

## Suspected paths

- `modules/engine/src/render/RenderGraphExecutor.cpp` — `classifyLeaves` skips idle instrument leaves through `instrumentLeafCanSkip(ctx, t, li, capturing)`, and has an early skip for inaudible tracks. Neither checks whether the track is the internal record source (`ctx.recSrc`).
- `w.tapRec` is set from `ctx.recSrc`, but only leaves that actually render push frames into `internalQueue_` (`RenderGraphWaves.cpp` tap scan, `RenderMainAudio.cpp` record tap). Skipped blocks push nothing, and the drain in `EngineRecording` appends only the frames it receives, so the take shortens by exactly the skipped blocks.
- `HybridBufferController::isTrackAnticipativeEligible` already refuses `recSrc` tracks and the freeze guard (`capturing`) is unrelated, so hybrid and freeze paths are not involved.

## Root-cause hypothesis

Confidence is high. Verified: with the guard added (a leaf that is `ctx.recSrc` never takes a skip path) the smoke test take is 8.000 beats and the attacks land on beats 0, 1, 2, 4, 5. The existing "record from another track" test only plays a sustained note, so it never crosses a silent block and missed the regression.

## Proposed remediation

Mark the internal record source (`recSource = ctx.recSrc > 0 && t.id() == ctx.recSrc`) in `classifyLeaves` and use it to block both skip decisions (early inaudible skip and `instrumentLeafCanSkip`) and as `w.tapRec`. Add the smoke test to the main suite so the silent-gap case stays covered.
