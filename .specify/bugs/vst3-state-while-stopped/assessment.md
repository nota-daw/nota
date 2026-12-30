<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Bug assessment for VST3 parameter edits lost while stopped

- Slug — `vst3-state-while-stopped`
- Created — 2026-12-30
- Source — [Nota issue #1579](https://github.com/nota-daw/nota/issues/1579)
- Verdict — valid
- Severity — high. A change the user made and sees on screen is silently missing from what is saved.

## Report and reproduction

Play, stop, wait about 11 seconds, set a parameter of a VST3 effect from Nota, read the plug-in's state and load it back. The old value returns. Seen with Melodyne 5 on an audio track. PitchNet does it until the first playback. The CLAP probes do not.

## Suspected paths

- `src/native/nota.engine/modules/pluginhost/src/backends/juce/JuceHostBackend.cpp` — `getState` reads the state with an edit still waiting.
- `src/native/nota.engine/modules/engine/src/render/RenderGraphExecutor.cpp` — a stopped audio track is skipped once its tail is quiet, so no block follows the edit.
- `src/native/nota.engine/modules/pluginhost/src/backends/clap/ClapState.cpp` — `tryGetState` delivers waiting edits first. The JUCE host has no such step.

## Root cause

Confidence is high. A VST3 processor gets parameter changes with an audio block. JUCE's `setValue` puts the change in a cache that only `processBlock` hands to the processor, and `getStateInformation` reads the processor's state without it. While the track renders, the next block closes the gap. On a stopped audio track there is no next block.

## Proposed remediation

Deliver waiting edits in the JUCE host before the state is read. This covers presets, projects, copies, racks and unloading at once. Keep the rules for when a track sleeps: rendering every stopped track for this would cost CPU all the time.

## Risks

- A block from the main thread while the plug-in plays would be a gap in its sound. Wait for the audio thread's own block in that case.
- The main thread must not wait for a plug-in that is stuck in a callback.
