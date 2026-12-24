---
name: nota-chord
description: How to turn single notes into chords with Nota Chord — chord types, custom shifts, strum, spread and folding into a key.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [midi, chords, harmony]
targets:
  device: { family: midi, kind: 1, version: 1 }
---

# Nota Chord

## What it is for

One key plays a whole chord: stabs, pads and one-finger harmonies, with strummed timing, wider
voicings, and added notes kept in a key.

## Signal flow

Played note → up to six shifts (semitones −12..+12, each with a velocity offset) → `spreadPercent`
(lifts shifts an octave) → `fold` into `foldKey` / `foldMode` (added notes outside the scale drop
a semitone into it) → strum (`strumMs`, note-ons low → high) → out, with the root if `keepRoot`.

## Parameters that matter

- `set_device_params` values: `type` (maj7, min7, sus4, 5th, major, minor, dom7, sus2, dim7, m7b5,
  aug, 6, m6, power, octave — sets the shifts), `shifts` (up to six offsets, overrides type),
  `strumMs` 0..100, `spreadPercent` 0..100, `keepRoot`, `fold`, `foldKey`, `foldMode`.
- One shift: `part: "slot"`, `partIndex` 1..6 — `slot[n].semitones`, `slot[n].on`,
  `slot[n].velocity` (−64..+63 added to the played velocity).

## Recipes

- **House stabs**: `type` "min7", `strumMs` 0, short notes in the clip.
- **Strummed guitar-like pad**: `type` "major", `strumMs` 30–50, `spreadPercent` 40.
- **Diatonic harmony**: `shifts` [4, 7] with `fold` true, `foldKey` and `foldMode` set to the song's
  key, so thirds become major or minor as the key needs.
- **Softer upper notes**: `slot[2].velocity` −20.

## Common mistakes

- Playing chords into Chord: every note gets the shifts and the result is a cluster.
- A fixed `type` in a song that changes key: use `fold` with the key.

## What to check

- `get_device_state`: `type`, `shifts`, `strumMs`, `spreadPercent`, `keepRoot`, `fold` /
  `foldKey` / `foldMode`; live `lastRoot`, `heldKeys`, `lastChord` (notes low → high) and
  `soundedNotes` (the strum's progress).
