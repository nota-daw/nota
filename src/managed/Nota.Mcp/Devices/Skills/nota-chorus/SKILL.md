---
name: nota-chorus
description: How to widen and thicken with Nota Chorus — Classic, Ensemble and Vibrato modes, warmth and width — and keep the low end mono.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [modulation, chorus, stereo, width, ensemble]
targets:
  device: { family: audio, kind: 25, version: 1 }
---

# Nota Chorus

## What it is for

Modulated delay voices that thicken and widen: lush pads and strings (Ensemble), shimmering
clean guitars and keys (Classic), and pitch vibrato (Vibrato).

## Signal flow

Input → `mode` voices (Classic: 2 voices L / R on 8 ± 5 ms; Ensemble: 3 voices 120° apart on
12 ± 6 ms; Vibrato: the pair on 3 ± 2.5 ms, wet only) swept by a sine LFO (`rateHz` or `sync` +
`division`, `offsetDeg`) by `amountPercent`, with `feedbackPercent`, `warmthPercent` (a dark
bucket-brigade line) and `hpfHz` on the wet → `widthPercent` → `mixPercent`.

## Parameters that matter

`set_device_params` values: `mode`, `rateHz` 0.02..8, `division`, `sync`, `offsetDeg` 0..180,
`hpfHz` (0 = off, or 20..2000), `amountPercent`, `feedbackPercent` −90..+90 (past ±60 it rings),
`widthPercent` 0..200, `warmthPercent`, `mixPercent`.

## Recipes

- **Lush pad**: `mode` "Ensemble", `rateHz` 0.6, `amountPercent` 50, `warmthPercent` 30,
  `mixPercent` 40.
- **80s clean guitar**: `mode` "Classic", `rateHz` 0.8, `amountPercent` 40, `offsetDeg` 180,
  `mixPercent` 50.
- **Keep bass mono**: on a bass, `hpfHz` 200–300 so only the upper harmonics are chorused.
- **Vibrato**: `mode` "Vibrato", `rateHz` 5–6, `amountPercent` 30.

## Common mistakes

- Chorus on sub bass or kick: mono compatibility and punch suffer; use `hpfHz`.
- Too much `widthPercent` on the master: check the mix in mono.

## What to check

- `get_device_state`: `mode`, `voices`, `state`, the delay range (`delayMinMs`, `delayMaxMs`),
  `maxCents` (largest detune), `voicesNow`, `locked`, `bpm`, output peaks.
- Text ids: 0 = a one-line summary, 1 = the live reading, 2 = a guide to the parameter values.
- `run_device_action` id 0 restarts the LFO (free run: from phase 0), id 1 clears the delay lines
  (stops a ringing feedback loop), id 2 resets the meters.
