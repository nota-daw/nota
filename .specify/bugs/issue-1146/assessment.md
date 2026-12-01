# Bug Assessment: Slow Arrangement audio import

- **Slug**: issue-1146
- **Created**: 2026-11-30
- **Source**: https://github.com/nota-daw/nota/issues/1146
- **Verdict**: valid
- **Severity**: high

## Symptom and reproduction

Importing long MP3 files into Arrangement can appear stuck while processing or warping. In native API measurements a 65-second MP3 took 8.2 seconds to analyze and 4.4 seconds to warp, while a 130-second file took 31.4 and 16.6 seconds respectively. Indefinite hanging has not been reproduced.

## Suspected code paths

- `modules/media/src/StreamingAudioSource.cpp` seeks before every page read.
- `modules/media/src/codecs/Mp3Codec.cpp` no longer tracks the logical decoder cursor after the refactor.
- `modules/engine/src/clips/ClipWarpOps.cpp` can return zero while a background warp job still needs publication.

## Root cause hypothesis

High confidence for MP3 slowdown: redundant seeks cause the gapless decoder to rewind on successive pages. An isolated 65-second decode took 4.2 seconds with repeated seeks and 24 ms when contiguous seeks were skipped. Warp completion has a separate potential publication race.

## Proposed remediation

Restore logical MP3 decoder position tracking and efficient contiguous reads, maintaining correct random seeks and gapless output. Ensure warp polling reports work until the job is published or discarded, and avoid blocking on a cancelled worker. Check import liveness before polling. Add regression tests for MP3 seeking and warp completion, compare performance, and run native and smoke checks.

## Risks & Considerations

MP3 decoder delay and padding affect logical frame offsets. Streamed playback must retain existing real-time safety and waveform accuracy. Cancellation and concurrent imports must not publish stale warp caches.

## Follow-up, 2026-12-01

The entire Arrangement window can intermittently stop responding while importing. Clip placement synchronously primes the stream, and waveform requests on the UI thread can reach synchronous page reads through the peak and RMS queries. On a synthetic 130-second MP3, the waveform request faulted in 736 pages synchronously. A stalled file read therefore blocks window events as well as progress.

Prime the stream in the import job, collect the final peak and RMS overview on the first decode even when a cached preview is available, and have Arrangement and the clip editor use that overview for streamed waveforms.
