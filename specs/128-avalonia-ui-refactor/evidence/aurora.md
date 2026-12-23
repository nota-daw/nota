# 031 · Separate Aurora modulation and refresh state

Base b98b22a08, implementation 71b7226ce. Apple M4 Max, macOS 26.6.2 arm64,
.NET 10.0.100, Release, disposable headless fixtures.

## SC-001 and SC-002 · cases and ownership

The card previously scanned matrix values and tracked the last snapshot in
Build. The card still supplies live reads, labels and edit callbacks.

1. AuroraTests.MatrixAndFixedRoutesFollowTheirSource checked the strongest
   route, fixed filter priority, envelope cutoff deduplication, amp and route
   count. Changing one LFO left the other destination unchanged.
2. ReopeningStartsWithAnIndependentRefresh verified the initial update, steady
   state and subsequent change. The first reader stayed at four calls.
   The --aurora-null suite retained independent audio render checks.

Build FLOW fell from 250 to 228 and SIZE from 1188 to 1148.

A temporary headless DeviceChainView replay compared the base and the five
changes together. Switching to an audio track removed the old live callback,
refreshers and faders. Reopening installed distinct bindings and retained the
full parameter vector. The check covers host registrations, not GC timing.

## Aurora refresh measurements

Identical temporary instrumentation drove the real Mod page in a 700 × 260
headless window at scale 1, targeting 30 Hz. Each frame changed mtx2_3 and
every sixth frame changed mac0dest. The test ran the device refresher and
live callback and captured a rendered frame. Every run had one registered device refresher. The engine rendered 1600 frames
at 48 kHz per update, in blocks of 256 plus a tail. Playing used MIDI note
60 at velocity 0.7. Each run warmed up for 30 s then measured 1800 frames
over 60 s. Other builds ran in the background for some pairs.

| Transport | Pair | Build | p50 ms | p95 ms | p99 ms | UI thread bytes | XRuns | p95 change |
|---|---|---|---:|---:|---:|---:|---:|---:|
| stop | 1 | base | 33.363 | 36.495 | 39.858 | 607857848 | 0 | — |
| stop | 1 | candidate | 33.421 | 37.596 | 39.209 | 607785232 | 0 | +3.0% |
| stop | 2 | base | 33.347 | 37.472 | 39.785 | 597145920 | 0 | — |
| stop | 2 | candidate | 33.422 | 38.831 | 42.376 | 607766384 | 0 | +3.6% |
| stop | 3 | base | 33.435 | 37.520 | 40.360 | 607808424 | 0 | — |
| stop | 3 | candidate | 33.443 | 37.872 | 40.182 | 597159072 | 0 | +0.9% |
| play | 1 | base | 33.381 | 38.653 | 43.046 | 607805376 | 0 | — |
| play | 1 | candidate | 33.497 | 38.818 | 41.721 | 607805152 | 0 | +0.4% |
| play | 2 | base | 33.414 | 38.185 | 41.149 | 607815008 | 0 | — |
| play | 2 | candidate | 33.459 | 38.487 | 40.392 | 607799824 | 0 | +0.8% |
| play | 3 | base | 33.418 | 38.387 | 40.556 | 607811192 | 0 | — |
| play | 3 | candidate | 33.425 | 38.361 | 40.828 | 607828384 | 0 | -0.1% |

Neither transport state met the 10% p95 investigation threshold in two pairs.
No XRuns were recorded. The headless run used no audio output device, so
audible interruptions could not be assessed. No audio callback instrumentation
or raw trace is included.

## Verification

[Platform build and smoke](https://github.com/nota-daw/nota/actions/runs/50883239144) passed on Linux.

Local checks passed for 306 unit tests, --device-tabs, --imports,
--localization and the changed-file architecture check (5 keys, 0 above candidate limits).
The combined 028–032 check on b98b22a08 passed 310 unit tests and the
architecture self-test, with 34 measured keys and none over their limits.
Existing smoke and headless registrations remain in place.

The local arm64 base smoke run exceeded two render overload timing limits under concurrent load. No limits changed.

No user-visible or file-format change. No new dependencies or native edits.
New sources carry the project headers. Spec Kit convergence review for
031-aurora at 71b7226ce found no open acceptance gaps.
