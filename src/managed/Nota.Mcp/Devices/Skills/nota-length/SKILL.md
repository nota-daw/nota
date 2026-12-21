---
name: nota-length
description: How to set note lengths with Nota Length — synced, fixed ms or a share of the held length — for staccato, legato and humanised gates.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [midi, length, gate, legato]
targets:
  device: { family: midi, kind: 3, version: 1 }
---

# Nota Length

## What it is for

Forces note lengths after the fact: tight staccato plucks from sloppy playing, every note a 1/8,
long legato lines, or lengths that follow velocity and pitch.

## Signal flow

Incoming note → base length by `mode` (sync `division`, fixed `ms`, or `gatePercent` of how long
it was held) from `startFrom` (note-on or note-off) → modifiers (`velToLenPercent`,
`keyToLenPercent`, `randomPercent`) → `legato` (each note lasts until the next) and `clipLimit`
(no note crosses its bar line) → out.

## Parameters that matter

`set_device_params` values: `mode` (sync / ms / gate), `division` (1/32 … 1/1, dotted and
triplets), `ms` 10..2000, `gatePercent` 10..200, `startFrom`, `velToLenPercent` and
`keyToLenPercent` (−100..+100), `randomPercent`, `legato`, `clipLimit`.

## Recipes

- **Tight pluck**: `mode` "sync", `division` "1/16".
- **Mono synth legato**: `legato` true for gliding lines.
- **Expressive**: `velToLenPercent` +40 so accented notes ring longer.
- **Note-off triggers (release samples)**: `startFrom` "note-off", short `ms`.

## Common mistakes

- Expecting a change in the clip: Length changes what plays, not the clip's notes.
- `legato` with chords: each note waits for the next one, chords smear.

## What to check

- `get_device_state`: the settings plus `baseLengthMs` at the current tempo, `lastNote` (in and
  out, held and forced lengths), `sounding`, `finished`.
