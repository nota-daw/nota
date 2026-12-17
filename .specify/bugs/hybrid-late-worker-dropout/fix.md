# Bug Fix: Hybrid lookahead drops a block when its worker is late after a handoff

- **Slug**: hybrid-late-worker-dropout
- **Fixed**: 2026-12-16
- **Assessment**: ./assessment.md
- **Status**: applied

## Summary

The lookahead worker no longer learns about a handoff only at its next 3 ms poll. The audio thread
now wakes it with a non-blocking futex notify, as `AudioThreadPool` does. The first chunk after a
handoff is short (256 frames), and a worker that arrives after the audio thread has entered the
block hands the track back for live rendering instead of claiming it. A new `dropTicks` counter
counts the blocks a track went silent, and the hybrid smoke checks print it.

## Changes

| File | Change | Notes |
|------|--------|-------|
| `src/native/nota.engine/modules/engine/src/render/HybridBufferController.h` | modified | `kPrimeFrames`, wake word + parked count, `dropTicks`, `noteDropRt`, wake/park helpers |
| `src/native/nota.engine/modules/engine/src/render/HybridBufferController.cpp` | modified | futex park/wake replaces the 3 ms idle `wait_for`; audio thread wakes on handoff, activation and slots with room for a chunk; priming chunk; late-claim relinquish; control-thread events wake the parked worker |
| `src/native/nota.engine/modules/engine/src/render/RenderGraphExecutor.cpp` | modified | count both silent-leaf (drop) paths |
| `src/native/nota.engine/modules/engine/include/nota/engine/Diagnostics.h` | modified | `HybridStats::dropTicks` |
| `src/native/nota.engine/modules/engine/src/api/EngineCoreApi.cpp` | modified | copy `dropTicks` |
| `src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h` | modified | `NotaHybridBufferStats::drop_ticks` (appended) |
| `src/native/nota.engine/modules/c_abi/src/nota_engine_core.cpp` | modified | fill `drop_ticks` |
| `src/managed/Nota.Engine/Interop/WireTypes.Audio.cs` | modified | `NativeHybridBufferStats.DropTicks` |
| `src/managed/Nota.Engine/EngineDiagnostics.cs` | modified | `LookaheadStatistics.DropTicks` |
| `tests/Nota.SmokeTest/MainRoutingHybridTests.cs` | updated test | messages print `misses` and `drops`; `ShiftedRepeat` / `Edits` return the stats |
| `tests/Nota.SmokeTest/DiskStreamingAndHybridBufferTests.cs` | updated test | message prints `misses` and `drops` |

## Diff Highlights

```cpp
// handoffToWorkerAfterRtBlock (audio thread)
sl.owner.store(Owner::Worker, release);
wakeWorkerRt(); // fetch_add + notify_one only while the worker is parked (AR-6)

// workerLoop claim
if (nextSample <= rtCursorSample_.load(seq_cst))
    sl.owner.store(Owner::Realtime, seq_cst); // too late: let the audio thread render live
else
    preRenderSlot(...);                         // priming chunk: kPrimeFrames right after a handoff
```

## Tests Added or Updated

- `MainRoutingHybridTests` (all four hybrid checks) and `DiskStreamingAndHybridBufferTests` "hybrid lookahead":
  each now reports `misses` and `drops`, so a CI failure shows whether the worker was late or the data was wrong.
  The checks still require exact parity with realtime rendering.

## Local Verification

- `cmake --build src/native/nota.engine/build` (Windows, MSVC, Release) → built; 60/60 native tests passed.
- `clang-format -i` (19.1.5, root `.clang-format`) on every changed C/C++ file.
- `dotnet build Nota.sln -c Release` → 0 errors.
- Smoke test (`Nota.SmokeTest.dll`): every hybrid check passes with `misses=0, drops=0, diff=0`
  (route disconnect/undo/reconnect `hits=23`; ring wrap `hits=190`; hybrid lookahead `hits=48`).
  Overall `SMOKE TEST FAILED (4)` locally. The failures are timing checks that never enable `Lookahead = Auto`
  (`RenderPoolTests`, `HostedRenderPoolTests`, `TwinTests`: VST3 render-pool deadlines, overloaded late
  blocks, Twin preset 56.8 ms), so the hybrid worker is never started in them. They depend on this machine's load.
- The intermittent macOS failure was not reproduced locally. The macOS CI run is the real check.

## Deviations from Assessment

- Prompt wake uses the audio thread's non-blocking futex notify, the assessment's "alternative". It replaces
  the bounded spin from the preferred option. The engine already does this on the audio thread
  (`AudioThreadPool`), so it adds no idle CPU, and the worker sleeps without a timer between wakes.
- Added a late-claim relinquish (not in the assessment): a worker that finds the audio thread already in the
  block it was about to render hands the track back instead of starting a chunk the audio thread would drop.

## Follow-ups

- Watch the macOS CI runs for a while. A hybrid failure with `drops>0` would mean the worker still loses the
  race; one with `drops=0` and `diff>0` would point to wrong data and reopen the stale-cache hypothesis.
- The perf-threshold flakes on shared runners (render CPU ratio, Remote note latency, tremolo cost) are a separate problem.
