---
name: nota-velocity
description: How to shape MIDI dynamics with Nota Velocity — curves, compand, fixed values, output range and random variation.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [midi, velocity, dynamics, humanize]
targets:
  device: { family: midi, kind: 4, version: 1 }
---

# Nota Velocity

## What it is for

Reshapes note velocities: tame a heavy-handed controller, make soft notes audible, fix every hit
to one level (drum machines), squeeze dynamics into a range, or add subtle random variation.

## Signal flow

Incoming velocity → `mode` (curve: `drive` > 1 makes soft notes louder, < 1 quieter; compand:
`drive` > 1 stretches to the edges, < 1 squeezes to the middle; fixed: `fixedValue`) → output
range `outLow`..`outHigh` → random (`randomOn`, `randomAmount`, `randomDirection`) → out.

## Parameters that matter

`set_device_params` values: `mode`, `drive` 0.25..4 (1 = linear), `fixedValue` 1..127, `outLow` /
`outHigh`, `randomOn`, `randomAmount` 0..64, `randomDirection` (both / up / down).

## Recipes

- **Even out a performance**: `mode` "compand", `drive` 0.6, `outLow` 60, `outHigh` 110.
- **Machine-like hats**: `mode` "fixed", `fixedValue` 90, then `randomAmount` 6 for life.
- **Soft controller**: `mode` "curve", `drive` 1.5.

## Common mistakes

- An output range so narrow every note sounds the same when variation was wanted.
- Random on a part already humanised: it can sound sloppy.

## What to check

- `get_device_state`: the settings, `curve` (the output for inputs 1, 16, 32 … 127 before
  random), `lastNotes` (in → out velocity), `notesShaped`.
