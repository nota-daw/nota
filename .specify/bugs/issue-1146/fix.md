# Bug Fix: Slow Arrangement audio import

- **Slug**: issue-1146
- **Fixed**: 2026-11-30
- **Assessment**: ./assessment.md
- **Status**: applied

## Summary

The MP3 decoder tracks its logical frame position, allowing contiguous streaming reads without repeated rewinds while retaining gapless random access. Background warp polling waits until the finished cache has been installed or discarded, and cancellation no longer joins an unfinished worker in the polling call.

## Changes

- `modules/media/src/codecs/Mp3Codec.cpp` tracks logical position and decodes forward to seek targets.
- `modules/engine/src/clips/ClipWarpOps.cpp` reports pending work until background completion and publication.
- `MainWindow.AudioImport.cs` checks liveness before polling.
- `tests/test_media.cpp` compares sequential and random MP3 reads against a full decode.
- `CHANGELOG.md` records the fix.

## Local Verification

- Release native media, engine C++ and C ABI tests passed.
- `scripts/build.sh` passed, including the full smoke test. An earlier smoke test and standalone performance rerun failed render-pool overload thresholds.
- Release application build passed. Debug app build failed in existing `Program.cs` on missing `WithDeveloperTools`.
- Native MP3 reproduction, 65 seconds: peaks 39 ms, analysis 144 ms, warp 528 ms. For 130 seconds: 51 ms, 927 ms and 2954 ms.

## Deviations from Assessment

None.

## Follow-up, 2026-12-01

Streamed import jobs now prime playback on their worker and keep the peak and RMS overview built during decode. Clip placement uses the prepared buffer. Arrangement and the clip editor opt into overview reads for streamed samples. Session and take previews also use the overview when Arrangement refreshes them. The clip waveform API offers exact queries and an overview option. At high zoom, displayed streamed waveforms use 512-frame blocks.

Regression checks cover import with a cached preview, waveform levels for warped and unwarped clips without synchronous page reads, and playback matching the synchronous warp immediately after the first completed poll.
