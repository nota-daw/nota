# 036 · Preserve active dynamics gestures across refresh

Base c9ae7e953, implementation a9dcf2adf. Apple M4 Max, macOS 26.6.2 arm64,
.NET 10.0.100, Release, disposable headless fixtures.

## SC-001 and SC-002 · cases and ownership

At c9ae7e953 the Shutter and EQ knob builders separately wired Begin, Set,
End and idle refresh. DynamicsParameter now retains one parameter index.
DynamicsKnob binds one control and returns a refresh callback owned by its section.

- D1 · DynamicsChecks dragged the real small-card threshold and selected EQ
  band's frequency. Only Shutter parameter 0 and EQ parameter 12 respectively
  changed in full parameter snapshots. DynamicsTests verified begin/write/end
  targeting, continuous values and discrete snapping.
- D2 · An engine update during each drag left the knob in place. Releasing and
  ticking restored the engine position. The pure test verified that dragging
  skips the position read and idle refresh ignores sub-tolerance differences.

Shutter keeps normalized steps. The large EQ still uses its band conversion and
the small EQ retains logarithmic frequency/Q and linear gain/output. EQ selection
owns rebuilt band callbacks. Compressor, Ceiling, Auto Gain, Lens, other EQs and
sidechain rows retain their distinct meters, ranges and routing. Build flow fell
from 115 to 111 for EQ and 169 to 165 for Shutter.

## Matched performance runs

Identical temporary Avalonia headless capture, 30 Hz target, scale 1,
48 kHz offline engine, 1,600 samples per frame in blocks of 256 plus a tail.
Playing added MIDI note 60 once per second. 1420×260, Shutter threshold and Dynamic EQ band index 2 gain swept each frame with both large cards visible. Two registered ticks per frame.
Each run warmed up for 30 s then captured 1,800 frames over 60 s.
Frame intervals include UI dispatch and rendering. Bytes are current-thread
managed allocations. No physical output was used, so audibility is unassessed.

| State and pair | Base p50/p95/p99 ms | Candidate p50/p95/p99 ms | p95 change | Bytes before / after | Xruns before / after |
|---|---|---|---:|---|---|
| stop 1 | 33.265/41.054/53.990 | 33.363/37.491/43.964 | -8.7% | 502137336 / 501500704 | 0 / 0 |
| stop 2 | 33.448/37.252/38.518 | 33.372/38.075/51.480 | +2.2% | 501522416 / 501640936 | 0 / 0 |
| stop 3 | 33.338/38.110/43.257 | 33.231/42.499/61.448 | +11.5% | 501558352 / 502279944 | 0 / 0 |
| play 1 | 33.437/40.265/59.180 | 33.384/36.900/38.563 | -8.4% | 565993664 / 564562504 | 0 / 0 |
| play 2 | 33.375/37.654/38.955 | 33.345/37.731/38.875 | +0.2% | 564448992 / 564382016 | 0 / 0 |
| play 3 | 33.390/37.671/38.730 | 33.359/37.456/38.829 | -0.6% | 564416936 / 564525824 | 0 / 0 |
| stop isolated | 33.501/37.737/39.368 | 33.500/38.095/39.632 | +0.9% | 501614040 / 501492048 | 0 / 0 |

The third stopped pair overlapped local builds and showed an 11.5% p95
increase with higher tail latency. After those builds and the parallel
sampler workload ended, the isolated repeat differed by 0.9% at p95 and
0.264 ms at p99. The increase did not reproduce. Playing comparisons stayed
below the trigger. Refresh counts stayed constant and no xruns appeared.


## Verification

[Platform build and smoke](https://github.com/nota-daw/nota/actions/runs/51020636847) passed on Linux.

Local checks passed for 323 unit tests, --device-tabs, --imports,
--localization and the changed-file architecture check (6 keys, 0 above candidate limits).
The combined 033–037 check on develop 90cd7d9ea passed 327 unit tests and the
architecture self-test, with 37 measured keys and none over their limits.
Existing smoke and headless registrations remain in place.

The arm64 base build and smoke passed with NOTA_UNIVERSAL_BINARY=OFF. The original --device-tabs and --imports routes also passed on the base. Matched stopped and playing measurements are in the evidence. No physical audio output was assessed.

No user-visible or file-format change. No new dependencies or native edits.
New sources carry the project headers. Spec Kit convergence review for
036-dynamics at a9dcf2adf found no open acceptance gaps.
