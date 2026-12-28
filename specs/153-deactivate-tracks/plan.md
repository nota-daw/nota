# Implementation Plan: Deactivate tracks

**Branch**: `feat/545-deactivate-tracks` | **Date**: 2026-12-26 | **Spec**: [spec.md](spec.md)

## Summary

A saved, undoable `active` flag on each track, an effective state derived through its
groups, and a hosted plug-in adapter that can give its instance back and load it again.
Background loading (specs/113) already covers the way back.

## Technical Context

**Language/Version**: C++20 engine, C ABI, C# / .NET 10, Avalonia

**Primary Dependencies**: no new ones

**Storage**: `TrackDto.Active`, written only when off; project format v41, so an older build refuses the file instead of playing the track

**Audio-Thread Impact**: one flag check per track per block; no allocation, lock or plug-in release on the audio thread

**Testing**: engine self-tests, `tests/Nota.SmokeTest`, `tests/Nota.ModularUiTest`, `tests/Nota.ArchitectureTests`, the perf gate

## What the code does today

- A muted track is already skipped in `RenderGraphExecutor`, unless it keys a sidechain, feeds a monitor, is cued, or has a plug-in editor open. Its latency still counts in `DeviceOps::trackLatency`, and its plug-ins stay loaded.
- Undo snapshots share device objects with the live graph. Dropping a device from the track would therefore free nothing, so the adapter has to let go of its instance in place.
- `PluginEffect` and `PluginInstrument` already live without an instance: `live_` gates the audio thread, `pendingState_` holds the settings, and `attach` applies them when `PluginLoader` finishes.

## Approach

- **Flag**: `Track::active`, copied in `cloneTrack`, set through `republishWithTrack` like `editLink`. A batch setter covers a selection in one undo step.
- **Effective state**: worked out over the group chain when a graph is published and kept on the graph. Undo, redo, group moves and project load all publish, so they need no code of their own.
- **Render**: an off track is skipped before the editor, key, cue, monitor and capture exceptions, in both `RenderGraphExecutor` and `RenderMainAudio`. The MIDI pre-pass, live MIDI, recording and Session launch skip it too, and `anySolo` ignores it. Held notes are released when it goes off. It cuts at once, as mute does; there is no fade.
- **Latency**: `trackLatency` returns 0 for an off track; the routing plan does the same.
- **Unload**: on each `servicePluginLoads` (the app's UI timer), not on publish, because a rack edit doesn't publish, a residency pass compares each hosted device, rack children included, with its track's effective state.
  - *Off*: clear `live_`, close the editor, save the settings, then release the instance on the message thread from `servicePluginLoads`, once no render can still hold it (the rule `SnapshotHistory` uses: two renders after replacement, or audio stopped).
  - *On*: request a load ticket as at insertion. An unload that hasn't happened yet is just cancelled.
  - A new load state, `Unloaded`, lets the card tell "off" from "loading" and "failed". A load still in progress is abandoned.
- **Creation while off**: a plug-in added, pasted or opened on an off track starts `Unloaded`. The loader starts nothing before the next service call, so project load can set the flag right after making the track.
- **What needs the instance**: parameter names, counts and text aren't available while unloaded. Resolved automation lanes keep their index and id; labels fall back to the last known name. Writes to parameters while unloaded are refused, not lost silently.
- **C ABI and `Nota.Engine`**: `nota_engine_set_tracks_active` (a set, one undo step), `nota_track_get_active` (own state), `nota_track_is_off` (effective) and `nota_track_loading_plugins` (for the header's note).
- **App**: menu items in `BuildTrackMenu` and `BuildTracksMenu`; `edit.toggleClipActive` falls through to tracks when no clip is selected and the headers were last used; `Inactive.Set(…, interactive: true)` for the look; a new power `GlyphKind`; clips take the existing `InactiveVeil`; the device panel gets its note and **Activate**. The Arrangement's part lives in `ArrangementTrackActivity`, the rule and the look every view shares in `TrackPower`, and the panel's chip in `TrackChip`, so the large views don't grow.

## Risks

| Risk | Answer |
|---|---|
| Releasing an instance the audio thread still uses | Release only after the render count passes; run the stress test under ASan |
| Settings change on the round trip | Same get-state / set-state path as saving a project; compare the bytes in a test |
| A plug-in that misbehaves when destroyed | Same exposure as deleting the device today |
| Undo perf gate (`edit-warp-split`) | Skip the residency pass when no track is off and none was before |

## Constitution Check

Issue #545 exists; the mockup is agreed; real-time rules hold; plug-in code stays in `pluginhost/`; no dependency change. Pass.
