---
name: nota-flanger
description: How to get jet sweeps, hollow combs, through-zero-like effects and vibrato from Nota Flanger.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [modulation, flanger, comb, lfo]
targets:
  device: { family: audio, kind: 23, version: 1 }
---

# Nota Flanger

## What it is for

A comb filter on a short delay swept by an LFO: jet-plane sweeps on drums and guitars, metallic
resonances on synths, subtle movement, or pitch vibrato at full wet.

## Signal flow

Input → delay around `delayMs` swept by the LFO (`waveform`, `rateHz` or `sync` + `division`,
`depthPercent`, `stereoDeg` between the channels) → feedback (`feedbackPercent`: positive = jet,
negative = hollow, past ±85 it rings) → `mixPercent` (50 = deepest notches, 100 = vibrato).

## Parameters that matter

`set_device_params` values: `waveform` ("Sine" / "Triangle" / "Saw"), `rateHz` 0.02..8 (sets free
run), `division` (sets Sync), `sync`, `stereoDeg` 0..180, `delayMs` 0.1..8 (shorter = higher
notches), `depthPercent`, `feedbackPercent` −95..+95, `mixPercent`.

## Recipes

- **Classic jet on a drum bus**: `delayMs` 2–3, `depthPercent` 80, `feedbackPercent` +70,
  `sync` true with `division` "1/1" or "2/1", `mixPercent` 50.
- **Hollow guitar**: `feedbackPercent` −60, `rateHz` 0.3, `stereoDeg` 90.
- **Vibrato**: `mixPercent` 100, `delayMs` 1–2, `rateHz` 5, `feedbackPercent` 0.

## Common mistakes

- Feedback past ±85 with loud input: sharp resonant peaks — watch `peakDb` and the output peaks.
- Flanging a whole mix: phasey and thin; use it on parts or for short transitions.

## What to check

- `get_device_state`: `mode` (jet / hollow / resonant / through), the sweep (`tauMinMs`,
  `tauMaxMs`, live `tauLMs` / `tauRMs`), `notchHz` with `notchMinHz` / `notchMaxHz`, `nullDb`,
  `peakDb`, `locked`, `bpm`, output peaks.
- Text ids: 0 = a one-line summary, 1 = the live reading, 2 = a guide to the parameter values.
- `run_device_action` id 0 restarts the LFO (free run: from phase 0), id 1 clears the delay line
  (stops a ringing comb), id 2 resets the meters.
