---
name: nota-pendulum
description: How to make generative arpeggios with Nota Pendulum — balls swinging across a held chord, sync, motion and scale.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [instrument, generative, arpeggio, keys]
targets:
  device: { family: instrument, kind: 8, version: 1 }
---

# Nota Pendulum

## What it is for

Generative keys: hold a chord and 2–6 balls swing across it; each chord degree a ball crosses
plays, weaving an arpeggio that drifts and evolves. Ambient beds, intros, polyrhythmic textures.

## Signal flow

Held chord → `balls` swinging between the walls (`ratePercent`, `sync` with `division` or
`freeSeconds`, `motion` Linear / Pendulum / Ease / Bounce, `spreadPercent` drifting them apart) →
notes quantised (`quantize`), ordered (`sort`), optionally snapped to `scale` → the built-in
voice (`wave` Keys / Glass / Saw / Sqr / Bell) → out. `hold` keeps the chord, `firstNote` plays
the chord's first note on press.

## Parameters that matter

`set_device_params` values: `balls` 2..6, `ratePercent` −100..100 (0 stops, negative reverses),
`sync`, `division`, `freeSeconds` 0.1..4, `motion`, `quantize`, `sort`, `spreadPercent`, `hold`,
`firstNote`, `wave`, `scale` ("Off" or "A minor penta" style), `restart` (restart every ball now).
Voice, envelope and spread details: raw edits with the `guide` ids.

## Recipes

- **Ambient bed**: `balls` 4, `sync` false, `freeSeconds` 2–3, `motion` "Pendulum",
  `spreadPercent` 40, `wave` "Glass", `hold` true.
- **Tight polyrhythm**: `balls` 3, `sync` true, `division` "1/8", `quantize` "1/16".
- **Stay in key**: `scale` "D dorian".

## Common mistakes

- Expecting notes without a held chord (or `hold`).
- Spread at 100 with few balls: long gaps.

## What to check

- `get_device_state`: `summary`, `guide`, `activeVoices`, `heldChord`, `lastNote`,
  `barPosition`, `balls` (phase, position, direction, note, time to the wall, rate, fired),
  `barNotes` (generated notes on the bar's 1/16 grid), `transportRolling`.
