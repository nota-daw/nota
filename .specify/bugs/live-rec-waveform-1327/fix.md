<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Bug fix for live recording waveform jumping and vertical seams

- Slug: `live-rec-waveform-1327`
- Source: issue #1327
- PR: #1354

## Change

### Native engine

- `src/native/nota.engine/modules/engine/src/recording/RecordingTypes.h`: add a 3-level min/max peak pyramid (`kPeakLevels = 3`, `kPeakBlockFrames = {256, 4096, 65536}`) on `CaptureLane`.
- `src/native/nota.engine/modules/engine/src/recording/RecordingOps.h`: declare `audioRecordPeaksRange` and `updateLanePeaks`.
- `src/native/nota.engine/modules/engine/src/recording/EngineRecording.cpp`: clear/size the peak pyramid in `beginCaptureLayout` and `activateLoopPunch`, and call `updateLanePeaks` in `drainInputQueue` for both linear appends and loop-punch overwrites (including wrap boundaries).
- `src/native/nota.engine/modules/engine/src/recording/EngineRecordingAudio.cpp`:
  - Add `laneMonoAt`, `sampleLanePeak` (greedily consuming aligned blocks from the coarsest level down, with raw-sample head/tail), and `updateLanePeaks` (recomputing touched L0 blocks and propagating through L1 and L2).
  - Replace the decimated loop in `audioRecordPeaks` with exact `sampleLanePeak` reads covering the full `[0, total)` buffer with no dropped remainder.
  - Add `audioRecordPeaksRange(outMinMax, maxPoints, fromBeat, toBeat, trackId)` converting beat offsets (or seconds when `captureTempoMap_` is active) to frame ranges independent of `total`, writing sentinel `min = 1, max = -1` for buckets outside captured frames.
  - Extend `audioRecordSelfTest` with checks for single-sample transient capture, trailing remainder coverage, sentinel buckets, bit-identical peak stability across 3x growth (> 65,536 frames, exercising L2), and loop overwrites recomputing both upward and downward.
- `src/native/nota.engine/modules/engine/include/nota/engine/Recorder.h`, `src/native/nota.engine/modules/engine/src/api/ClipAndAutomationApi.cpp`, `src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h`, `src/native/nota.engine/modules/c_abi/src/nota_engine_core.cpp`: expose additive `nota_engine_audio_record_peaks_range` / `Engine::Recorder::audioRecordPeaksRange`.

### Managed engine and UI

- `src/managed/Nota.Engine/Interop/NativeMethods.cs`, `src/managed/Nota.Engine/Recorder.cs`: add `ReadAudioRecordPeaksRange`.
- `src/managed/Nota.App/WaveformPainter.cs`: add `FillSteps` to draw contiguous valid min/max columns as closed step polygons without internal SrcOver seams at any DPI scale.
- `src/managed/Nota.App/ArrangementView.LaneControl.cs`: pass `originBeat` (`LoopStart` in loop mode, `AudioRecordStartBeat` otherwise) to `DrawRecPeaks`, query only visible integer pixels `[Math.Floor(vx0), Math.Ceiling(vx1))` with a growable reusable `_recPeaks` buffer (no 512 cap), and render via `WaveformPainter.FillSteps`.
- `tests/Nota.ArchitectureTests/Baseline.json`: lower `SIZE|Nota.App:Nota.App.ArrangementView.LaneControl|` from `2268` to `2264`.
- `tests/Nota.SmokeTest/Program.cs`: add managed smoke checks through `Recorder.ReadAudioRecordPeaksRange` (signal, sentinel buckets, stability as take grows).
- `CHANGELOG.md`: add `[Unreleased]` entry under `### Fixed`.

## Why

Fixing bucket boundaries to beat/second offsets independent of buffer length prevents already-recorded columns from moving as the take grows. The 3-level peak pyramid avoids both `step` aliasing and O(total) block scans on long takes. Rendering contiguous valid spans as closed step polygons guarantees uniform coverage with translucent `RecWave` across all DPI scales, and slicing to visible pixels eliminates the 512 DIP barcode cap.
