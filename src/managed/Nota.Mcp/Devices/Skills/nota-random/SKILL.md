---
name: nota-random
description: How to add controlled randomness with Nota Random — pitch, velocity, timing, drops and octaves, per note or per bar, with a lockable seed.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [midi, random, generative, humanize]
targets:
  device: { family: midi, kind: 5, version: 1 }
---

# Nota Random

## What it is for

Variation and generative movement: humanised timing and velocity, melodies that wander, hats that
drop notes, octave jumps — repeatable through a seed, and lockable to repeat one roll.

## Signal flow

Incoming note → roll with probability `chancePercent` (per note or per bar, `rate`) → offsets:
pitch ±`noteRangeSemitones`, velocity ±`velocityRange`, late shift up to `timingMaxMs`, octave
±`octaveRange`, shaped by `distribution` (gauss, even, walk) → drop with `skipPercent` →
`stayInScale` snaps into C major → out. `seed` makes rolls repeatable; `locked` repeats the roll of
`lockBar` every bar.

## Parameters that matter

`set_device_params` values: `chancePercent`, `noteRangeSemitones` 0..12, `velocityRange` 0..64,
`timingMaxMs` 0..100, `skipPercent`, `octaveRange` 0..2, `distribution`, `rate` (per-note /
per-bar), `stayInScale`, `seed` 0..999 or `reroll` true, `locked`, `lockBar`.

## Recipes

- **Humanise**: `chancePercent` 100, `velocityRange` 8, `timingMaxMs` 8, everything else 0.
- **Ghostly hats**: `skipPercent` 20, `velocityRange` 15.
- **Wandering melody in key**: `noteRangeSemitones` 5, `distribution` "walk", `stayInScale` true
  (C major — put a Nota Scale after it for other keys).
- **Keep a roll you like**: `locked` true (with `lockBar`), or note the `seed`.

## Common mistakes

- `stayInScale` expecting the song's key: it snaps into C major; follow it with Nota Scale.
- Timing randomness on tight drums: flams; keep `timingMaxMs` small.

## What to check

- `get_device_state`: the settings plus live `bar`, `notesIn`, `changed`, `skipped`, `queued`
  and `lastNote` (in → out pitch and velocity, delay, skipped).
