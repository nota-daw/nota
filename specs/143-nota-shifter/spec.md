# Nota Shifter

[Issue #1376](https://github.com/nota-daw/nota/issues/1376) · 2026-12-21 · develop

**Mockup**: [`mockup.html`](mockup.html) — L (700 × 260) and S (260 × 260) device cards in Studio Dark and Studio Light across Pitch, Freq, Ring, LFO and MIDI states.

## User scenarios and testing

### US1 · Tune an insert (P1)

A musician adds Nota Shifter to a stereo track. A sustained note moves an octave
at +12 st. Switching to Freq moves every partial by the same Hz value. Ring
produces both sidebands. Turning Dry/Wet to zero recovers the source.

### US2 · Animate repeats (P2)

A producer sets a quarter-note echo with feedback. Changing tempo changes the
spacing. Each repeat shifts further. With delay off, the stereo LFO or the
input envelope can still modulate the pitch.

### US3 · Play and recall (P3)

A performer opens the MIDI tab, selects a MIDI track and bends a held
note. Internal mode restores manual tuning. Reopening the project restores
the sound, including the selected source.

### US4 · Understand the current sound (P2)

A musician switches modes and MIDI control during playback. Both sizes reveal
the active mode and source. The compact card offers four useful knobs even in
MIDI mode. Inactive controls keep their values and ignore accidental edits.

### Edge cases

Silence must decay without runaway feedback. Zero spread keeps equal channels
together. Missing MIDI must not leave a stale transposition. Switching modes
keeps inactive settings available when switching back.

## Requirements

- FR-001. Provide Pitch with semitones, cents and window, signed Hz shift and
  ring modulation with optional drive. Include Wide, spread and dry/wet.
- FR-002. Provide a switchable delay in milliseconds or beat divisions with
  feedback and low-pass tone control.
- FR-003. Offer all ten LFO shapes, duty, phase or spin, sample-and-hold
  width, synced offset, rate and amount. Add an envelope follower with attack,
  release and signed amount. Show depths in mode units.
- FR-004. Allow Internal or MIDI tuning, source selection, glide and 0–24 st
  pitch bend range.
- FR-005. Match the [Live 12 panel](https://www.ableton.com/en/live-manual/12/live-audio-effect-reference/#shifter)
  grouping with tuning and delay on the left, two waveform traces centrally,
  envelope beside them and mode and output on the right. Adapt to Nota themes.
- FR-006. Support automation, preset recall, duplication and project recall.
- FR-007. Keep the two existing card sizes. Clarify mode, modulation,
  MIDI control and numeric units. Show a short explanation of each mode.
  Swap the first two compact controls to Glide and Pitch bend in MIDI mode.

### Key entities

One insert owns its controls and optional MIDI track reference. Echo history
and held notes are transient.

## Success criteria

- SC-001. On 440 Hz, +12 st yields 880 Hz, +100 Hz yields 540 Hz,
  Ring at 100 Hz yields 340 and 540 Hz, within 2 Hz on steady tones.
- SC-002. At 120 BPM a quarter-note delay spaces echoes 500 ms apart.
  Both modulation sources audibly change the output and all ten shapes are selectable.
- SC-003. Recall all three modes without losing settings. Verify each panel
  in both routing states, including glide and bend on an instrument track.
- SC-004. In both sizes, changing modes and routing refreshes labels, active
  controls and modulation marks without writing parameters. In Random S&H
  horizontal dragging cannot edit Duty. All values fit in light and dark themes.

## Clarifications

The existing L and S layouts are the baseline. Show the sources assigned to
tuning when their amount is nonzero. No new audio controls or saved state.

## Assumptions

Live 12 is the reference. Middle C is unison for MIDI Pitch. MIDI in Freq and
Ring selects the note frequency. Match documented behavior and layout with
independent audio processing and Nota controls.
