# Implementation Plan: Unwarped audio keeps its place in time when the BPM changes

**Branch**: `feat/147-tempo-keeps-audio-time` | **Date**: 2026-12-23 | **Spec**: [spec.md](spec.md)

## Summary

On a flat BPM change, every arrangement clip with Warp off gets a new beat so that its time stays
the same, as an edit of the Tempo lane already does. The graph records the BPM its positions are
for, so undo can convert old positions and the audio thread gets tempo and positions together.
Reasons and rejected options: [research.md](research.md). Fields: [data-model.md](data-model.md).

## Technical Context

**Language/Version**: C++20 (engine); C# / .NET 10 for tests only

**Primary Dependencies**: none new

**Storage**: project format unchanged

**Audio-Thread Impact**: one comparison per block. The transport takes the BPM from the graph
snapshot instead of a queued command (AR-4, AR-5). No allocation, lock or I/O (AR-6). All
conversion runs on the authoring thread.

**Testing**: `tests/Nota.SmokeTest` through the C ABI, the native tempo self-test, existing tempo,
take, freeze and mapping checks

**Target Platform**: macOS, Windows, Linux

**Performance Goals**: SC-004, a BPM drag over 200 audio clips; undo at an unchanged BPM as fast as now

**Constraints**: specs/146 take-over keeps clips on their beats

## Approach

1. **Graph** (`model/Graph.h`, `Graph.cpp`): add `flatBpm`; `publishRaw` stamps it.
2. **Conversion** (new `core/EngineTempoPlacement.cpp`): one function that takes a graph and a
   target BPM and clones only the tracks that hold unwarped clips or takes. A file of its own,
   because `EngineLifecycle.cpp` is already over 1,000 lines.
3. **`setBpm`** (`core/EngineTransport.cpp`): convert, stamp and publish once, without an undo step.
   It replaces the loop that handles only `retainedTiming` clips, which keep their exact anchor.
   Scale the start of a linear arrangement recording in progress. Skip all of it while `tempoHeld`.
4. **Undo, redo, take retry** (`publishRaw` with `restored`): convert a copy when `flatBpm` differs.
5. **Audio thread** (`core/Transport.h`, `render/RenderBlockLoop.cpp`): take the flat BPM from the
   graph when it is attached; `setBpm` stops sending `SetBpm` for a flat tempo.
6. **Freeze**: set the frozen audio's playback BPM for audio tracks with only unwarped clips.
7. **Docs**: `CHANGELOG.md`, `FEATURES.md` and the manual say that Warp decides what follows the
   grid, and name drum samples with Warp off as the case that changes.

## Risks

- **Step 5 changes how every BPM change reaches the render**, warped and MIDI-only projects
  included. It is done and tested on its own before the conversion is switched on.
- **Tests that expect today's positions.** Those that change must be shown to encode the old rule;
  none is loosened to pass.
- **Warp builds publish graphs in the background** (#1451). Their graphs start from the current one,
  so they carry the current `flatBpm`; a check runs a BPM drag with both kinds of clip.
- **Drum samples with Warp off leave the grid.** Accepted in the spec; it has to be in the release notes.

## Constitution Check

| Principle | Before research | After design |
|---|---|---|
| 0. Issue first | #1450 | Same |
| I. Real-time safety | Pass | Pass: one comparison, conversion off the audio thread |
| II. Boundaries | Pass | Pass: no C ABI change, no JUCE |
| III. Licensing | Pass | Pass: no dependency; the new file carries the SPDX header |
| IV. Verification | Pass | Pass: smoke test extended, see [quickstart.md](quickstart.md) |
| V. One change per PR | Pass | Pass: the envelope defect of the Tempo lane stays out (R6) |
| VI. Docs in sync | Pass | Step 7 |
| VII. Spec first, mockup for UI | Pass | Pass: no UI, no mockup |
| VIII. Safety rules kept | Pass | Pass |
| IX. Native readability | Pass | Pass: conversion in its own file, `clang-format` on changed files |

No violations to justify.

## Project Structure

```text
specs/147-tempo-keeps-audio-time/   spec, plan, research, data-model, quickstart, checklists
src/native/nota.engine/modules/engine/src/
├── model/       Graph.h, Graph.cpp
├── core/        EngineTempoPlacement.cpp (new), EngineTransport.cpp, EngineLifecycle.cpp,
│                EngineRuntime.h, Transport.h
└── render/      RenderBlockLoop.cpp
src/native/nota.engine/modules/engine/CMakeLists.txt   the new file
tests/Nota.SmokeTest/   TempoAudioTimeTests.cs (new), Program.cs
```

**Structure Decision**: engine only. There is no `contracts/`: no external interface changes.
