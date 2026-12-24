---
name: nota-forge
description: How to build saturation and distortion with Nota Forge — three stages, serial, parallel, mid/side or multiband routing, and modulation.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [distortion, saturation, multiband, harmonics]
targets:
  device: { family: audio, kind: 17, version: 1 }
---

# Nota Forge

## What it is for

A multi-stage saturator: from subtle harmonic warmth to fuzz and wavefolding, on drums, bass,
synths, vocals or a bus — with routing that keeps the low end clean (multiband) or treats mid and
side apart.

## Signal flow

Input → `amountDb` (drive into the stages) → three stages, routed by `routing` (Serial 1→2→3,
Parallel averaged, MidSide — stage 1 the mid, 2 the side, 3 the recombined, Multiband — stage 1
below 180 Hz, 2 the mids, 3 above 2.4 kHz); each stage has type (Tube, Diode, Tape, Fuzz, Digital,
Fold), drive, out, feedback, bias, tone and width → `wetPercent` → `outputDb`. An LFO sweeps the
drive (`lfoDrivePercent`, `lfoSync` + `lfoDivision` or `lfoHz`); the envelope brightens the tone
(`envTonePercent`). `oversampling` 1/2/4/8.

## Parameters that matter

- Globals (`set_device_params` values): `routing`, `amountDb` 0..30, `wetPercent`, `outputDb` ±24,
  `lfoDrivePercent`, `envTonePercent`, `lfoSync`, `lfoDivision`, `lfoHz`, `oversampling`, and the
  master offsets `masterTonePercent`, `masterBiasPercent`, `masterWidthPercent` (0 / 0 / 100 = neutral).
- One stage: `part: "stage"`, `partIndex` 1..3 — `stage[n].on`, `stage[n].type`,
  `stage[n].drivePercent`, `stage[n].outDb` (±12), `stage[n].feedbackPercent`,
  `stage[n].biasPercent` (±100; asymmetry adds even harmonics), `stage[n].toneDb` (±12 tilt around
  800 Hz), `stage[n].widthPercent` (0..200).

## Recipes

- **Warm bus**: Serial, only stage 1 on, Tape, drive 20–30 %, `amountDb` 3–6, `wetPercent` 100.
- **Bass that cuts through on small speakers**: Multiband; stage 1 off or very low drive (clean
  lows), stage 2 Tube with drive 50 %, stage 3 Diode with drive 30 %.
- **Wide dirty synth**: MidSide; stage 1 Tube for the mid, stage 2 Fuzz with width 150 % for the side.
- **Rhythmic grit**: `lfoDrivePercent` 50, `lfoSync` true, `lfoDivision` "1/8".

## Common mistakes

- Digital or Fold without oversampling: harsh aliasing (`aliasingWarning`).
- Too much drive into a mix bus: compare at equal loudness with `outputDb`.
- Saturating sub bass in Serial routing: intermodulation muddies chords; use Multiband.

## What to check

- `get_device_state`: `routing`, `stages` (each with its THD and harmonics), the whole device's
  `thdPercent`, `flavor` and `harmonicsDb`, `transferCurve`, live `lfo`, `driveModulation`,
  `envelope`, `aliasingWarning`, peaks and RMS, `latencySamples`, `cpuPercent`.
- Text ids: 0 = a one-line summary, 1 = the live reading, 2 = a guide to what each 0..1 value means.
- `run_device_action` id 0 restarts the LFO (free run: from phase 0) and resets the meters.
