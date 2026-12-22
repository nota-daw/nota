# Nota Fossil — four layers of project audio

[Issue #1348](https://github.com/nota-daw/nota/issues/1348) · 2026-12-19 · develop

## User scenarios and acceptance

1. P1 — A player inserts Fossil from the browser, plays a chord with the Amber choir sound, changes presets and releases the keys. Each note starts immediately and the tails die away.
2. P1 — A producer picks different project audio for Attack, Body, Harmonics and Tail. They can hear each in isolation, change its level and keep the resulting timbre when the original is removed.
3. P2 — A performer edits the sound in L, switches to S and adjusts Blend, Age, Motion and Volume. Switching back preserves edits. A saved project recalls the same sound.

4. P1 — A player can shape a chord by touch. Soft keystrokes sound round, hard strikes bring out the attack and high partials, and individual sustained notes can swell, bend or change colour.
5. P1 — A musician can audition 24 factory sounds spanning keys, plucks, pads, bass, leads and textures without supplying clips.

## Requirements

- FR1. Offer a polyphonic MIDI instrument with deterministic attack transient, sustained pitched body, partials and ambience, playable without external content.
- FR2. Capture an independent timbre from each chosen audio source. Keep the previous layer on empty or unavailable input. Allow explicit recapture and factory sounds.
- FR3. Provide level and enable per layer, pitch and mod, voice mode, tuning, glide, envelope, filter, stereo and modulation. Expose parameters for automation.
- FR4. Match the approved Studio Dark mockup and shared themes. L 700 × 260 has wheels, Layers, Sources, Envelope, Modulation and Global/Voice. S 260 × 260 keeps all four traces and four macro knobs.
- FR5. Persist captures and controls in presets and projects. Loading older projects is unchanged.

## Success criteria

All four isolated layers produce finite audible output. All disabled gives silence. Repeat renders match across block sizes. 24 presets are selectable, retaining the original three IDs. At equalized gain, soft and hard notes have different spectra. Pressure, slide and bend affect the addressed note independently. New notes start without stale expression. Reopening restores captured values without the source. No audio callback allocation or file access.

## Assumptions and clarification

Capture is an explicit snapshot of audio characteristics for resynthesis. Editing a recording does not silently change saved patches. No online training, automatic project surveillance or continuous input recording.

## Source selection after playtesting

A player picking a layer can match the track to Arrangement by name and colour, distinguish repeated clips by timeline position and see the selected track after the picker closes. Duplicate clip names must not identify an arbitrary track. Older patches may resolve by a unique clip name. A missing or ambiguous source is a saved capture, never a numeric track reference.
