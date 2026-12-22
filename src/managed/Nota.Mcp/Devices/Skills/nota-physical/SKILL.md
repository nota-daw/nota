---
name: nota-physical
description: How to design mallet, bell, metal and drum sounds with Nota Physical — strikes, two resonator banks and their partials.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [instrument, physical-modelling, percussion, mallet]
targets:
  device: { family: instrument, kind: 2, version: 1 }
---

# Nota Physical

## What it is for

Modal percussion: a mallet and / or a filtered noise burst strikes one or two tuned resonator
banks. Marimbas, vibraphones, bells, kalimbas, metallic hits, tuned drums and glassy plucks.

## Signal flow

Strike (mallet and / or noise burst) → resonator 1 and, when on, resonator 2; the structure is
"1>2" (res 1 feeds res 2) or "1+2" (both struck), balanced by the res mix → output. Each resonator
has 16 partials (ratio, amplitude, ring time).

## Parameters that matter

No values in units: set raw parameters with `set_device_params` raw edits by index or stable id.
The `guide` readout lists every parameter with its id and what each 0..1 value means; read it
before editing.

## Recipes

- **Marimba**: one resonator with a bar-like type, a soft mallet, short-to-medium decay.
- **Bell**: a bell-like resonator type with long ring time, a harder mallet, res 2 on slightly
  detuned for beating.
- **Metallic hit for sound design**: noise burst plus mallet, both resonators, structure 1+2.

## Common mistakes

- Res 2 settings changed while it is off (`res2On` false): nothing changes.
- High notes with many partials above Nyquist: check which partials still sound.

## What to check

- `get_device_state`: `summary`, `guide`, `activeVoices` / `maxVoices`, `mono`, `lastNoteHz`,
  `outputPeakDb`, `res1Type`, `res2Type`, `res2On`, `structure`, and `res1` / `res2` — each
  resonator's 16 partials exactly as tuned (ratio, Hz, amplitude, ring time, whether audible;
  see `res1Audible`, `res2Audible`).
