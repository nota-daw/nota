# Implementation Plan: Stable automation lanes and return-bound send lanes

**Branch**: `feat/636-stable-automation-lanes` | **Date**: 2026-12-24 | **Spec**: [spec.md](spec.md) | **Issue**: [#636](https://github.com/nota-daw/nota/issues/636)

## Summary

Give every automation lane an id kept in the track snapshot, bind a send lane to its return's track
id, save both, and let the MCP lane tools take the id or a description of the target. The lane's
index stays the engine's working address; the id is looked up at the edge.

## Technical Context

**Language**: C++20 engine, C# / .NET 10. No new dependency.
**Storage**: project format 39 -> 40.
**Testing**: `tests/Nota.SmokeTest` (`--lane-ids`, `--sends`), native Catch2, the full Windows build.
**Constraints**: nothing new on the audio thread. The render plan ignores send lanes, as before.

## Decisions

| Decision | Why | Not chosen |
|---|---|---|
| `TrackLane::id`, `int32`, from one engine counter that starts at 1 | Copies with the track snapshot, so undo, redo and device moves keep it for free | An id made from the target: it changes when a device moves |
| The counter is saved as `nextLaneId` | FR-001: an id removed before a save must not come back after a reopen | Highest id + 1 on load |
| The counter is left out of change detection | Adding a lane and undoing it must leave the project unmodified | |
| `TrackLane::returnId` holds the return's track id; `lane_info` still reports the return's position now | The app reads positions and stays as it is | Storing the id in `deviceIndex`: two meanings for one field |
| Send lanes are saved as `returnTrack`, a document index | Track ids are given anew on every load; every other cross-track link is saved this way | Saving the live track id |
| Track lanes are restored after all tracks exist | A return can come after the tracks that send to it | A second pass for send lanes only, which would reorder lanes |
| Clipboards drop send envelopes on a project reset | Track ids start over, so a copied id would name another project's return | Stamping each clipboard with a project number |
| A clip taken to another track takes its send envelopes along, like Volume and Pan | FR-013; the return is the same from any track | |
| MCP arguments are flat and optional, resolved in `LaneAddress` | One place for every refusal; a nested object costs more of the tool list budget | New tools per addressing mode |

## Constitution Check

| Principle | Status |
|---|---|
| 0 Issue first | #636 |
| I Real-time safety | Pass: message-thread edits on snapshots; no render path change |
| II Boundaries | Pass: seven new C ABI calls; P/Invoke in `Nota.Engine/Interop` |
| III Licensing | Pass: SPDX headers, no dependency |
| IV Verification | New smoke suite `--lane-ids` |
| VI Docs | CHANGELOG, FEATURES.md, user docs EN + RU |
| VII Spec first | Done; no UI, no mockup |
| IX Native gates | `clang-format`, strict warnings, public headers under 180 lines |

## Source Code

```text
src/native/nota.engine/modules/
├── dsp/include/nota/dsp/rt/AutomationTypes.h            # TrackLane::id, returnId
├── engine/src/automation/EngineAutomationLaneIds.cpp    # new: ids, send lanes
├── engine/src/tracks/TrackLifecycle.cpp                 # return delete, track copies
├── engine/src/clips/ClipClipboardOps.cpp                # envelopes that travel with clips
└── c_abi/{include/nota/nota_engine.h,src/nota_engine_automation.cpp}
src/managed/
├── Nota.Engine/{AutomationLanes,TrackCollection.Editing}.cs, Interop/
├── Nota.Infrastructure/Persistence/{AutomationLaneState,ProjectMigrations,ProjectModel,ProjectService}.cs
└── Nota.Mcp/Tools/{LaneAddress,AutomationTools}.cs
tests/Nota.SmokeTest/AutomationLaneIdTests.cs
```

## Compatibility

`laneIndex` still works for one release. The add tools now return the id instead of the index, so a
caller that fed their result back as `laneIndex` has to pass it as `laneId`; list_automation gives
both. Older builds refuse a format 40 project, as with every format change.
