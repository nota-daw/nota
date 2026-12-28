<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Text of GitHub issue #1456. Labels: enhancement, area: clip-editor. Milestone 0.63.2. -->
# Draw an audio clip's wave as it sounds, put ADSR in the envelope list, fill clip title bands

## Problem

- Editing a clip's Volume envelope changes the sound but not the wave behind the line, in the clip
  editor or in the Arrangement. The ADSR does change the wave, but it is not shown while Volume or
  Pan is edited.
- Volume and Pan are in the Envelope tab, the ADSR in a tab of its own, though both shape the
  same clip.
- On a trimmed clip the envelope is spread over the whole sample, so points do not stand over the
  sound they change.
- A Tinted clip's name sits on the same pale fill as its content and is easy to miss.

## Proposal

- Draw the wave as sample × gain × ADSR × Volume in the editor and in the Arrangement, live during a
  drag, with the unshaped sample pale behind it in the editor. Pan does not change the wave.
- Put ADSR in the list with Volume and Pan and remove its tab. Every ADSR control and gesture stays;
  Reset covers it. The shape that is not being edited shows as a faint dashed line with its name.
- Lay the envelope over the played part of the sample.
- Give Tinted clips a title band filled with the track colour, with the name in readable ink.

## Out of scope

Sound, saved projects, the Solid clip style, clips in the Session grid, how MIDI notes are drawn.

Spec and mockup: `specs/148-clip-wave-as-heard/`. Builds on #116.
