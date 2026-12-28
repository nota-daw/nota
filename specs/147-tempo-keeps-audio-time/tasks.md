# Tasks: Unwarped audio keeps its place in time when the BPM changes

**Input**: [spec.md](spec.md), [plan.md](plan.md), [research.md](research.md),
[data-model.md](data-model.md), [quickstart.md](quickstart.md)

Engine paths are under `src/native/nota.engine/modules/engine/src/`.

## Phase 1: Setup

- [x] T001 Build the unchanged engine and keep its library as the baseline for comparisons
- [x] T002 Add `tests/Nota.SmokeTest/TempoAudioTimeTests.cs` with the checks of quickstart.md and the
  `--tempo-audio-time` switch in `tests/Nota.SmokeTest/Program.cs`; run it on the baseline and
  note which checks fail

## Phase 2: Tempo and positions in one snapshot (blocks every story)

- [x] T003 Add `flatBpm` ("The flat tempo the positions in this graph are written for") to
  `model/Graph.h` and `inheritGraphLevel` in `model/Graph.cpp`; stamp it in `publishRaw`
  (`core/EngineLifecycle.cpp`)
- [x] T004 Take the flat BPM from the graph in `core/Transport.h` and `render/RenderBlockLoop.cpp`;
  publish instead of sending `SetBpm` in `core/EngineTransport.cpp`
- [x] T005 Run the existing tempo, take, warp and session checks: no position may differ yet

## Phase 3: User Story 1 - Aligned recordings stay aligned (P1)

**Independent test**: the steps of #1450 at 120, 121 and 125 BPM.

- [x] T006 [US1] Write the conversion in the new `core/EngineTempoPlacement.cpp`: clip start,
  envelopes, ADSR, take origin and beats per frame; add the file to `modules/engine/CMakeLists.txt`
- [x] T007 [US1] Call it from `setBpm` in `core/EngineTransport.cpp`, never while `tempoHeld`
- [x] T008 [US1] Move the start of a linear arrangement recording in progress in the same place
- [x] T009 [US1] Hold frozen audio of tracks with only unwarped clips in seconds (same file as T006)

## Phase 4: User Story 2 - Trying a tempo costs nothing (P1)

**Independent test**: 100 BPM changes and back; an edit undone at another BPM.

- [x] T010 [US2] Convert a copy of a restored graph whose `flatBpm` differs, in `publishRaw`
  (`core/EngineLifecycle.cpp`)

## Phase 5: User Story 3 - Warp decides what follows the grid (P2)

**Independent test**: MIDI, warped and unwarped clips on the same beats.

- [x] T011 [US3] Check that MIDI, warped clips, track automation, sections and the loop keep their
  beats, and that a take-over (specs/146) moves nothing, in `tests/Nota.SmokeTest/TempoAudioTimeTests.cs`

## Phase 6: Polish

- [x] T012 Compare a BPM drag over 200 audio clips with the baseline (SC-004)
- [x] T013 [P] Update `CHANGELOG.md` and `FEATURES.md`
- [x] T014 [P] Update the user manual (`../nota-docs`, English and Russian)
- [x] T015 `clang-format`, native tests, unit tests, headless UI checks and the full smoke test

## Dependencies

- Phase 2 blocks phases 3 to 5. Phase 4 needs T006. Phase 5 only checks.
- T013 and T014 can run in parallel; everything else is in order, mostly in the same files.
- MVP: phases 1 to 4. Story 1 alone would let undo break the alignment.
