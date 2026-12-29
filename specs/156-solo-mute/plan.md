# Implementation Plan: Solo and mute on tracks

**Branch**: `feat/370-solo-mute` | **Date**: 2026-12-28 | **Spec**: [spec.md](spec.md)

## Summary

A saved `soloSafe` flag on each track, one engine call that says for every track what its keys
show and whether its clips are heard, and one M key and one S key shared by every view.

## Technical Context

**Language/Version**: C++20 engine, C ABI, C# / .NET 10, Avalonia

**Primary Dependencies**: no new ones

**Storage**: `TrackDto.SoloSafe`, written only when on. No format bump: an older build ignores it and plays the same project

**Audio-Thread Impact**: one more atomic flag read where solo is read; no allocation or lock

**Testing**: engine self-tests, `tests/Nota.SmokeTest`, `tests/Nota.ModularUiTest`, `tests/Nota.ArchitectureTests`

## What the code does today

- `soloActs()` sets `anySolo`; `leafSolo` (own or a group's solo) lets a track through. With Main routed to other tracks (`MainAudioPlan`), solo also spreads along the plan: back to what a soloed bus hears, forward to the buses a soloed track plays through, whose own clips stay silent.
- Solo and mute are track atomics outside undo. Mute under solo is kept by `Track.SetSolo` in `Nota.Engine`.
- Each view paints its own M and S: `ChipToggle` (Arrangement), `Toggle` (Mixer), `MixToggle` (Session). The Mixer and Session follow the engine on every UI tick; the Arrangement reads mute and solo only on a reload.

## Approach

- **Flag**: `Track::soloSafe_`, copied in `cloneTrack` and `deepCloneTrack`. `heardInSolo()` = solo or solo safe on a track that isn't off. It replaces solo in `leafSolo` and the groups' solo fold in both render paths. `anySolo` still asks for a real solo, so solo safe silences nothing.
- **One rule for sound and picture**: the spread along `MainAudioPlan` moves to `render/SoloSpread.h`, called by the render and by the reading below, so they can't drift apart.
- **Reading**: `nota_engine_read_track_mix` fills `{track_id, flags}` for all tracks in one call: muted, soloed, solo safe, *silenced by solo* (nothing of it reaches the mix) and *clips not heard* (own mute, a group's mute, or solo). Control thread only; one call per view per tick.
- **`Nota.Engine`**: `Track.IsSoloSafe`, `TrackCollection.ReadMix`.
- **Rules in the app**: `TrackMix` holds what a press does (clear every solo, solo alone, solo safe). Solo alone switches the new solo on before the others go off, so the full mix never sounds in between.
- **Keys**: `TrackMixKey` draws every state and its tooltip; each view passes only its size and resting look. A press uses the left button only.
- **Arrangement**: `ArrangementTrackMix` keeps the last reading, repaints the keys in place and redraws the lanes when it changed, whoever changed it. Clips not heard get a veil at `0x6B` against `0xB0` for a deactivated track. A folded group's mini clips get it per track.
- **MCP**: `set_track_solo` takes an optional `safe`, so the tool list doesn't grow; `get_overview` reports `soloSafe`.

## Risks

| Risk | Answer |
|---|---|
| Marks differ from what is heard | Engine test compares the reading with the rendered level over groups, Main routing, mutes, solos and solo safe |
| Repainting while a fader is dragged | Keys repaint in place; headers aren't rebuilt |
| The Arrangement's large files grow | New code lives in `TrackMix.cs`, `TrackMixKey.cs` and `ArrangementTrackMix.cs` |

## Constitution Check

Issue #370 exists; the mockup is agreed; real-time rules hold; no dependency change; P/Invoke stays in `Nota.Engine/Interop`. Pass.
