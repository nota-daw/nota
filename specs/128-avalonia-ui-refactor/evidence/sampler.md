# 033 · Scope sampler cuts to their source

Base c9ae7e953, implementation 71d79eb7e. Apple M4 Max, macOS 26.6.2 arm64,
.NET 10.0.100, Release, disposable headless fixtures.

## SC-001 and SC-002 · cases and ownership

At c9ae7e953 the editor read sample metadata inline, the panel owned a bare frame
and two paths generated grid cuts. SamplerSource now reads through the same
ISamplerAccess adapters. The track and rack chain own engine access, including
live root changes. PCM stays scoped to one editor and its existing views.

- S1 · SamplerChecks loaded a 4,800-frame WAV and selected its manual midpoint
  cut via the pointer. The waveform selected frame 2,400 and Remove became active.
  SamplerTests exercised subdivision and beat grids with nonzero starts, exclusive
  endpoints and invalid tempo. SamplerSliceGrid owns rounding for both callers.
- S2 · On replacement with a different WAV of equal length the old editor's tick
  cleared the marker and disabled Remove. SamplerSliceSelection also rejected
  the same cut on a different sample, a boundary frame and a removed cut.
  The existing --sampler-slicing smoke route passed, including undo/redo.

The waveform, navigation, keys, filter, modulation and envelope types keep
drawing and coordinate conversion. They need no second copy of sample identity.
BuildEditor flow fell from 134 to 128 and panel construction from 136 to 124.

## Matched performance runs

Identical temporary Avalonia headless capture, 30 Hz target, scale 1,
48 kHz offline engine, 1,600 samples per frame in blocks of 256 plus a tail.
Playing added MIDI note 60 once per second. 760×260, two 2 s mono tones alternating every 60 frames with an editor rebuild and a continuous sweep of parameter 0. Each measured run included 30 replacements and one registered tick per frame.
Each run warmed up for 30 s then captured 1,800 frames over 60 s.
Frame intervals include UI dispatch and rendering. Bytes are current-thread
managed allocations. No physical output was used, so audibility is unassessed.

| State and pair | Base p50/p95/p99 ms | Candidate p50/p95/p99 ms | p95 change | Bytes before / after | Xruns before / after |
|---|---|---|---:|---|---|
| stop 1 | 33.346/40.383/103.342 | 33.377/37.579/100.463 | -6.9% | 440944256 / 441038592 | 0 / 0 |
| stop 2 | 33.224/37.914/101.467 | 33.446/38.955/103.961 | +2.7% | 440995736 / 440998928 | 0 / 0 |
| stop 3 | 33.298/39.955/105.048 | 33.272/41.312/104.839 | +3.4% | 440990416 / 440976616 | 0 / 0 |
| play 1 | 33.418/38.273/107.045 | 33.302/37.647/109.211 | -1.6% | 442742744 / 442712232 | 0 / 0 |
| play 2 | 33.376/37.687/107.166 | 33.377/37.791/106.308 | +0.3% | 446245152 / 442776920 | 0 / 0 |
| play 3 | 33.293/37.490/106.806 | 33.700/39.771/113.911 | +6.1% | 442809224 / 442743480 | 0 / 0 |

All six comparisons stayed below the 10% p95 threshold. The long tail
exists on both revisions during the repeated full editor rebuild workload
(30 replacements in 1,800 frames). No additional tick or xrun appeared.
Some stopped captures overlapped local builds. The playing runs also
showed no sustained increase.


## Verification

[Platform build and smoke](https://github.com/nota-daw/nota/actions/runs/51020324351) passed on Linux.

Local checks passed for 324 unit tests, --device-tabs, --imports,
--localization and the changed-file architecture check (8 keys, 0 above candidate limits).
The combined 033–037 check on develop 90cd7d9ea passed 327 unit tests and the
architecture self-test, with 37 measured keys and none over their limits.
Existing smoke and headless registrations remain in place.

The arm64 base build and smoke passed with NOTA_UNIVERSAL_BINARY=OFF. The original --device-tabs and --imports routes also passed on the base. Matched stopped and playing measurements are in the evidence. No physical audio output was assessed.

No user-visible or file-format change. No new dependencies or native edits.
New sources carry the project headers. Spec Kit convergence review for
033-sampler at 71d79eb7e found no open acceptance gaps.
