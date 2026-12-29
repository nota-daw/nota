# Tasks: Solo and mute on tracks

**Input**: [spec.md](spec.md), [plan.md](plan.md), [mockup.html](mockup.html)

## Phase 1: Foundation

- [x] T001 Engine self-tests in `tests/engine_cpp/test_track_solo.cpp`: the reading matches the rendered level over groups, Main routing, mute, solo and solo safe; off tracks aren't marked; duplicate keeps solo safe
- [x] T002 `soloSafe` and `heardInSolo` in `model/Track.h`, copied in `EngineLifecycle.cpp` and `TrackLifecycle.cpp`
- [x] T003 `render/SoloSpread.h`, used by `RenderMainAudio.cpp`; solo safe in both render paths
- [x] T004 Reading and setters in `TrackOps`, the C ABI and `Nota.Engine`

## Phase 2: See what is not heard (US1)

- [x] T005 [US1] `TrackMix.cs` and `TrackMixKey.cs`: states, tooltips, tinted M clears every solo
- [x] T006 [US1] The keys in the Arrangement, `MixerView.cs`, `MixerView.Compact.cs` and `SessionView.Mixer.cs`
- [x] T007 [US1] `ArrangementTrackMix.cs`: follow the engine on each tick; dim clips and a folded group's mini clips
- [x] T008 [US1] `StereoMapView.cs` takes the engine's reading

## Phase 3: Solo alone (US2)

- [x] T009 [US2] Alt-click in `TrackMix.cs`, the inspector's Solo included

## Phase 4: Solo safe (US3)

- [x] T010 [US3] Shift-click, the shield `GlyphKind`, and **Solo safe** in the track, tracks and Session menus
- [x] T011 [US3] Save and load in `ProjectModel.cs` and `ProjectService.cs`
- [x] T012 [US3] MCP: `set_track_solo` `safe`, `get_overview`, the script journal

## Phase 5: Finish

- [x] T013 Smoke tests `MuteSoloTests.cs`; window checks `TrackSoloChecks.cs`, in the build scripts
- [x] T014 `CHANGELOG.md`, `FEATURES.md`, `DESIGN.md`, Preferences → Shortcuts, user docs EN and RU
- [x] T015 `clang-format`, engine and unit tests, architecture check, all window checks, smoke test
- [x] T016 Before / after screenshots, dark and light

**Order**: Phase 1 first, then US1. US2 and US3 build on the keys from T005 and can go in either order.
