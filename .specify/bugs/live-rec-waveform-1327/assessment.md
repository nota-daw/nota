<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Bug assessment for live recording waveform jumping and vertical seams

- Slug: `live-rec-waveform-1327`
- Created: 2026-12-20
- Source: [Nota issue #1327](https://github.com/nota-daw/nota/issues/1327)
- Source host: `github.com` (allowlisted)
- Verdict: valid
- Severity: medium. During audio recording in Arrangement view, the entire live waveform jumps on every repaint, shows thin dark vertical seams inside solid regions, and turns into a barcode past 512 DIP.

## Report and reproduction

1. Arm an audio track (hardware input or record-from-track) at 120 BPM and press Record.
2. Record a few seconds of notes with pauses, then a sustained sound.
3. The waveform inside the red growing take box shifts across the whole take on every repaint, thin dark vertical lines drift inside loud sustained blocks, and widening past 512 DIP produces gaps between 1-DIP bars.

The settled clip after stopping is unaffected.

## Suspected paths

- `src/native/nota.engine/modules/engine/src/recording/EngineRecordingAudio.cpp` (`RecordingOps::audioRecordPeaks`): recomputes `buckets = min(maxPoints, total)`, `per = total / buckets` (dropping remainder frames), and scans with `step = max(1, per / 64)` over the whole capture buffer on every repaint (~30 Hz). As both `total` and `want` grow, bucket boundaries shift and the decimated sample phase changes nonlinearly.
- `src/managed/Nota.App/ArrangementView.LaneControl.cs` (`DrawRecPeaks`): caps `want = Clamp((int)r.Width, 1, 512)` and emits separate 1-DIP `AddRect` figures at fractional `x` positions into one `StreamGeometry` with translucent `RecWave` (`0xE0` alpha). Sub-pixel edges between independent figures composite at ~0.75 coverage (dark seams), overlapping edges brighten, and widths above 512 DIP leave gaps.

## Root-cause hypothesis

Confidence is high. Both causes were verified directly in source and measured on the attached issue screenshot (308 px inner box, column `x = 178` at 0.75 coverage in the solid block).

## Additional findings

- `RecWave` (`ArrangementView.cs:3773`) has `0xE0` alpha, so even integer-DIP `AddRect` figures can show hairline seams at fractional DPI scales (125%, 150%).
- `SessionView.Grid.cs:705` and `RemoteHub.Clips.cs:160` also call `audioRecordPeaks`, so keeping a multi-level cached peak pyramid per `CaptureLane` removes decimation and keeps preview cost bounded for long takes across all callers.
- Loop recording overwrites `l.buf` in place as `captureWritePos_` wraps (`EngineRecording.cpp`), so cached peak blocks must recompute on overwrite in both directions (upward and downward).
- Vertical centering mismatch between the live `Rec` box and the settled audio clip is unrelated (pre-existing) and tracked separately in #1353.

## Proposed remediation

Maintain a 3-level incremental min/max peak pyramid (`256`, `4096`, `65536` frames) per `CaptureLane`, upgrade `audioRecordPeaks` to read from it with no decimation or dropped remainder, add additive `audioRecordPeaksRange` (C ABI + `Recorder.ReadAudioRecordPeaksRange`) mapping fixed beat/second offsets to frames independent of `total`, slice `DrawRecPeaks` to the visible integer-pixel viewport with no 512-point cap, and render contiguous valid spans as closed step polygons via `WaveformPainter.FillSteps`.
