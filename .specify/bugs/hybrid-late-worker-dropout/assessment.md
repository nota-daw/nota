# Bug Assessment: Hybrid lookahead drops a block when its worker is late after a handoff

- **Slug**: hybrid-late-worker-dropout
- **Created**: 2026-12-16
- **Source**: pasted text (CI logs of runs 49605740703 and 49603900524; no GitHub issue, waived by the user)
- **Verdict**: likely valid, needs reproduction
- **Severity**: medium

## Report (verbatim or summarized)

> Smoke check "custom main hybrid route disconnect/undo/reconnect, live fader and arming match
> realtime rendering" intermittently fails on the macOS runner (runs 49605740703 develop push,
> 49603900524 PR #1283): `[FAIL] ... (hits=23, diff=0.02)`. Test:
> `tests/Nota.SmokeTest/MainRoutingHybridTests.cs` (`Edits`). The cache was used (hits=23), yet Auto
> output differs from Off by 0.02 (source amplitude 0.08). Suspected: a stale lookahead block
> consumed after a structural edit. Expected: Auto is bit-identical to Off.

Related failures from the same macOS runner during the last day:

- run 49549983408: `[FAIL] hybrid lookahead (hits=0, ant=2, live=1, ...)` (`DiskStreamingAndHybridBufferTests.cs:441`)
- run 49521419305: `[FAIL] custom main hybrid: ... across a cache ring wrap ... (hits=82 ...)` (needs > 128)

Linux and Windows pass the same checks.

## Symptom

With `Lookahead = Auto`, playback of a timeline track sometimes outputs one silent block instead of
the track's audio. The track's audio is missing from that block, so the Auto render differs from the
Off render by the track's level (`diff=0.02`). It happens only when the background worker has not
published the next chunk by the time the audio thread needs it. Expected: the Auto output is identical
to the Off output (cached when the worker is on time, rendered live when it is not) and never drops a block.

## Reproduction

1. Run the smoke test (`scripts/build.sh`) on a loaded or slow machine. The macOS GitHub runner
   (`macos-26`, 3 vCPU, `RenderThreads = 4`) hits it every few runs.
2. `MainRoutingHybridTests.Edits(Auto)`: after each structural edit (`DisconnectOutput`, `Undo`,
   `RouteOutputTo`), the next `Tick()` renders live and hands the source back to the worker. The `Tick()`
   after that, 4 ms later, needs the worker's first chunk.
3. If the worker wakes late and is still rendering that chunk, `tryConsumePreRendered` misses, the reclaim
   fails because `workerBusy` is set, and the leaf is filled with silence (`hybridDropTick`).

[NEEDS CLARIFICATION: not reproduced locally yet. The smoke message prints only `hits`. Adding
`CacheMisses` and a drop count to it would confirm that a drop, not stale data, caused the diff.]

## Suspected Code Paths

- `src/native/nota.engine/modules/engine/src/render/HybridBufferController.cpp:546-550` (`workerLoop`):
  when a pass does no work, the worker sleeps `cv_.wait_for(3 ms)`. Nothing wakes it on a handoff, because
  `handoffToWorkerAfterRtBlock` runs on the audio thread and cannot notify. So the first chunk after a handoff
  starts up to 3 ms late, plus OS timer slack (macOS timer coalescing often adds more than 1 ms). A 128-frame
  block at 48 kHz lasts 2.67 ms, and the test waits 4 ms between ticks.
- `HybridBufferController.cpp:395-411` (`handoffToWorkerAfterRtBlock`): it sets `readStartSample = writeEndSample = next`,
  so the slot holds no buffered audio at handoff. The audio thread needs the worker's first chunk within
  one block.
- `HybridBufferController.cpp:527` (`workerLoop`): the first chunk after a handoff is a full `kChunkFrames = 1024`
  frames. On a contended core, rendering it can take longer than the 2.67 ms the audio thread allows.
- `HybridBufferController.cpp:353-361` (`tryConsumePreRendered`, miss branch): `outDropTick = !reclaimOwnershipRt(...)`.
  If the worker is mid-chunk, the audio thread may not render the track itself (shared DSP state), so it drops the block.
- `src/native/nota.engine/modules/engine/src/render/RenderGraphExecutor.cpp:706-712` (`prepareHybridLeaves`): fills
  the leaf with zeros when `dropTick` is set. That is where the audible or measured silence comes from.

## Root Cause Hypothesis

Confidence: **medium**. The first suspicion was that a stale cached block survives an edit. The code does
not support it: every structural edit goes through `onGraphChanged` / `invalidate(true)` →
`fenceWorkersLocked`, which bumps the epoch, returns every slot to the audio thread, waits for any chunk in
flight and clears the published range. A stale chunk also fails the epoch check in `tryConsumePreRendered`.
The more likely cause is timing. After each handoff the slot holds zero buffered frames, and the worker
learns of the handoff only by polling every 3 ms. If it wakes late and is still rendering the chunk the
next block needs, the audio thread neither reads it nor renders the track, and outputs silence for that
block. This explains why the failure is intermittent, appears only on the oversubscribed macOS runner,
gives a diff about the size of one block of the source, and coexists with a non-zero hit count. It also
explains the sibling failures `hits=0` and `hits=82`, where the worker never catches up.

## Proposed Remediation

**Preferred**: make the first chunk after a handoff arrive within one block, and keep the worker from
dozing while a handed-off slot is empty.

1. In `workerLoop`, don't sleep 3 ms while any worker-owned slot in the current epoch has less than one
   chunk buffered ahead of the playhead. Yield or spin briefly instead, with a bounded budget, and fall
   back to the 3 ms wait only when every owned slot is comfortably ahead.
2. Render a short priming chunk first: when `writeEndSample == readStartSample` (a fresh handoff), render
   `min(kChunkFrames, 256)` frames, then return to full 1024-frame chunks. The first publish then lands
   well inside a block period even on a contended core.
3. Make the drop observable: add a `dropTicks` counter to `HybridBufferStats` and to the
   `LookaheadStatistics` C ABI and managed record, then print `misses` and `drops` in the smoke messages.
   A later failure will then tell whether the worker was late or the data was wrong.

**Alternatives**:
- Have the audio thread signal the worker on handoff without blocking, e.g. an atomic "handoff pending"
  flag the worker spins on, or a lock-free semaphore post where the platform guarantees it is
  wait-free. This wakes the worker sooner, but it touches the audio-thread rules (AR-6) and needs
  per-platform review.
- Accept occasional drops as the design and loosen the smoke checks (exactness only over blocks without
  a drop). This is cheaper, but it hides a real audible dropout and weakens the "Auto is identical to
  realtime" guarantee.

**Files likely to change**:
- `src/native/nota.engine/modules/engine/src/render/HybridBufferController.cpp`
- `src/native/nota.engine/modules/engine/src/render/HybridBufferController.h`
- the C ABI stats struct and `nota_engine_hybrid_stats` (`modules/c_abi/...`), `Nota.Engine/Interop/NativeMethods.cs`,
  `Nota.Engine/EngineDiagnostics.cs` / `LookaheadStatistics` (only if the drop counter is added)
- `tests/Nota.SmokeTest/MainRoutingHybridTests.cs`, `tests/Nota.SmokeTest/DiskStreamingAndHybridBufferTests.cs`
  (messages; assert `drops == 0`)

**Tests to add or update**:
- A native or smoke stress check: run `Edits(Auto)` many times (for example 50) with a CPU-burner thread
  pinned alongside, and assert zero drops and an identical result to Off.
- Include `misses` and `drops` in the three hybrid smoke messages, so a CI failure tells late-worker and
  wrong-data cases apart.

## Risks & Considerations

- **CPU**: a short spin or yield in the worker raises idle CPU while playing. Bound it, and spin only while
  a slot is critically low.
- **Audio-thread rules**: any change on the audio side (signalling, counters) must stay lock-free and
  allocation-free (AR-6). Counters are relaxed atomics, as the existing ones are.
- **User impact today is low**: the app never turns on `Lookahead = Auto`; only `Diagnostics.Lookahead`
  (tests, diagnostics) and the plug-in self-check in `EngineDeviceSidechain.cpp:511` do. The cost is
  CI: it blocks every PR into `develop` and the `develop` push itself.
- **Not verified**: the hypothesis is drawn from code and logs only. Add the drop counter first if the
  fix should be confirmed before the scheduling change.

## Open Questions

- [NEEDS CLARIFICATION: should `Auto` ever reach users? If not, would it be acceptable to keep these
  checks off the macOS runner instead of hardening the worker? The engine fix is recommended either way.]
- [NEEDS CLARIFICATION: is a bounded worker spin acceptable under the constitution's idle-CPU rules
  (see `.specify/bugs/idle-pool-spin`)?]
