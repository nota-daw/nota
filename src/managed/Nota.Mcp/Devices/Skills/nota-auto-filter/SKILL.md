---
name: nota-auto-filter
description: How to make sweeps, wah, envelope filters and rhythmic LFO filtering with Nota Auto Filter.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [filter, modulation, lfo, envelope, sweep]
targets:
  device: { family: audio, kind: 7, version: 1 }
---

# Nota Auto Filter

## What it is for

A resonant filter moved by an envelope follower and an LFO: build-up sweeps, auto-wah on funk
guitar or bass, rhythmic tremolo-filtering on pads, and filter drive.

## Signal flow

Input → `Drive` → filter (`Type`, `Slope`, `Morph`, `Circuit`; cutoff `Freq`, resonance `Res`) →
`Gain` → `Dry/Wet` → output. The cutoff (or the `Mod Target`) is moved by the envelope (`Env On`,
`Env Amt`, `Env Attack`, `Env Release`, `Env Hold`) and the LFO (`LFO On`, `LFO Amt`, `LFO Rate` or
`LFO Sync`, `LFO Wave`, `LFO Morph`, `LFO Stereo`, `LFO Offset`, `LFO Retrig`), smoothed by `Mod Smooth`.

## Parameters that matter

No values in units: every raw parameter is 0..1 and set with `set_device_params` raw edits. Read
text id 2 for what each value means (the cutoff in Hz, the division table) before setting.

## Recipes

- **Auto-wah**: Type band-pass or low-pass, Res high-ish, Env On with a large Env Amt, short Env
  Attack, medium Env Release, LFO off.
- **Rhythmic pad**: LFO On, LFO Sync on with an 1/8 or 1/16 division, LFO Amt medium, Env off.
- **Build-up sweep**: automate Freq slowly upward over 8–16 bars, Res medium.
- **Stereo movement**: LFO Stereo up so left and right cutoffs differ.

## Common mistakes

- Very high resonance with drive: sudden loud peaks — keep an eye on `outputPeakDb`.
- An envelope amount set without audio running: the follower needs signal to move.
- LFO Retrig on with a sparse part: the LFO restarts on every onset and sounds static.

## What to check

- `get_device_state`: `cutoffHz` / `cutoffRightHz` with `cutoffNote`, `baseCutoffHz`, live
  `resonance`, `envelopeDb` and `envelopeHeld`, `lfo` and `lfoPhaseDeg`, `onsets` and
  `onsetsLast2s`, the range over the last 2 s (`cutoffMinLast2sHz`, `cutoffMaxLast2sHz`).
- Text ids: 0 = a one-line summary, 1 = the live reading, 2 = a guide to what each 0..1 value means.
- `run_device_action` id 0 restarts the LFO (from its start phase; in Sync re-anchored to the
  current beat); id 1 resets the envelope follower.
