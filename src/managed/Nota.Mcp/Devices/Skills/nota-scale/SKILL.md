---
name: nota-scale
description: How to keep MIDI in key with Nota Scale — root and scale, custom notes, folding direction, range and Learn.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [midi, scale, key, harmony]
targets:
  device: { family: midi, kind: 2, version: 1 }
---

# Nota Scale

## What it is for

Snaps incoming notes into a key: no wrong notes from a controller, generative parts that stay in
key, and transposing within a scale.

## Signal flow

Incoming note (inside `rangeLow`..`rangeHigh`; others pass through) → snapped to the scale (`root`,
`scale` or custom `degrees` / `notes`) by `fold` (nearest, down, up) → `transpose` → out.
`followKey` moves the root with what is played; `learn` builds a custom scale from played notes.

## Parameters that matter

- `set_device_params` values: `root` (C..B), `scale` (major, minor, harmonic-minor, dorian,
  phrygian, lydian, mixolydian, penta, penta-minor, chromatic, custom), `degrees` (0..11 above the
  root) or `notes` (names) for a custom scale, `fold`, `transpose` ±24, `rangeLow` / `rangeHigh`,
  `followKey`, `learn` (true starts, false ends).
- One note on or off: `part: "note"`, `partIndex` a note name C..B, `note[C].on` — the scale turns custom.

## Recipes

- **Play in A minor with white and black keys**: `root` "A", `scale` "minor", `fold` "nearest".
- **Pentatonic jam**: `scale` "penta-minor" — almost nothing sounds wrong.
- **Capture a melody's scale**: `learn` true, play the melody, `learn` false.
- **Keep drums untouched on the same track**: set `rangeLow` / `rangeHigh` to the melodic range.

## Common mistakes

- Scale before an Arp versus after: before, the chord is snapped; after, every arpeggiated note is.
- Folding "up" on a bassline can jump a note above the next one.

## What to check

- `get_device_state`: `root`, `scale`, `degrees`, `notes`, `fold`, `transpose`, the range,
  `followKey`, `learning`; live `lastIn` / `lastOut`, `foldMap` (what each pitch class plays as),
  `heldPitchClasses`.
