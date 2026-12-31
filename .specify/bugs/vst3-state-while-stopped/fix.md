<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Bug fix for VST3 parameter edits lost while stopped

- Slug — `vst3-state-while-stopped`
- Issue — [#1579](https://github.com/nota-daw/nota/issues/1579)
- Assessment — [assessment.md](assessment.md)
- Status — applied

`JuceHostedPluginInstance` counts parameter edits, and how many of them a finished block has brought to the plug-in. Edits made in the plug-in's own editor count too. `getState` delivers waiting edits before it reads the state of a VST3 plug-in:

- The plug-in rendered in the last 250 ms: wait up to 100 ms for its own next block to take the edit.
- It is at rest, or no block came: run one silent block of up to 64 frames, with no MIDI. JUCE's process lock keeps it apart from the audio thread.
- It is still inside a block after 100 ms: read the state as before, without waiting longer.

Nothing changes for a plug-in without waiting edits, for Audio Units, or for when a track sleeps.

## Test fixture

The render probe is a JUCE plug-in, whose processor and controller share one object, so an edit was in its state at once and the bug could not show. A new parameter, "State from block", makes it save only what a block brought. It is off by default, and is not part of the saved state.
