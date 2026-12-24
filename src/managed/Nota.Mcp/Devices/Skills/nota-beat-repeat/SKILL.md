---
name: nota-beat-repeat
description: How to make tempo-synced stutters, glitch fills and rolls with Nota Beat Repeat.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [glitch, stutter, rhythm, repeat, fx]
targets:
  device: { family: audio, kind: 11, version: 1 }
---

# Nota Beat Repeat

## What it is for

Capturing a slice of the incoming audio on the beat and repeating it: stutters, drum rolls,
glitch fills at the end of a phrase, and pitched-down tape-stop-like repeats.

## Signal flow

Every `Interval` (shifted by `Offset`, with `Chance` and `Variation`) it captures a slice of
`Grid` length (`Triplet` for triplet grids) and repeats it for `Gate` beats → each repeat can drop
in `Pitch` (with `Pitch Decay`) and level (`Decay`, `Volume`) → optional `Filter On` (`Filter Type`,
`Filter Freq`, `Filter Width`, `Filter Narrow`) → `Mode` decides how repeats meet the input (Mix,
Insert, Gate) → `Mix`. `Repeat` holds a repeat on demand, `Latch` keeps it.

## Parameters that matter

All raw parameters are 0..1, set with `set_device_params` raw edits; text id 2 lists the interval
and grid divisions each value means.

## Recipes

- **End-of-phrase roll**: Interval 4 bars, Offset to the last beat, Grid 1/16, Gate 1 beat, Mode Insert.
- **Glitchy variation**: Chance 0.3–0.5, Variation up, Grid 1/32.
- **Pitched-down repeat**: Pitch negative with Pitch Decay, Decay medium.
- **Performance fill**: automate `Repeat` on for one beat (or run action id 1).

## Common mistakes

- Mode Mix on a full drum loop: the original and the repeats flam; Insert replaces the input.
- Expecting repeats while stopped: it follows the transport.

## What to check

- `get_device_state`: `mode`, `state` (idle / capturing / repeating), `pass` of `passes`,
  `repeatHeld`, `intervalBeats`, `sliceBeats` / `sliceMs`, `repeatGain`, `repeatPitchSt`, `filterHz`,
  levels (`inputDb`, `repeatDb`, `outputDb`), `bar` / `beatInBar`, `bursts`, `skipped`, `timeline`.
- Text ids: 0 = a one-line summary, 1 = the live reading, 2 = a guide to what each 0..1 value means.
- `run_device_action` id 0 resets (stops the repeat, clears timeline, meters and the burst count);
  id 1 fires a repeat now (ignores Chance; while the transport plays).
