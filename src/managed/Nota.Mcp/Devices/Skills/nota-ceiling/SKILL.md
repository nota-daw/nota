---
name: nota-ceiling
description: How to limit and finish a master with Nota Ceiling — ceiling, true peak, release and loudness targets — and read its meters.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [limiter, mastering, loudness, lufs, true-peak]
targets:
  device: { family: audio, kind: 14, version: 1 }
---

# Nota Ceiling

## What it is for

A look-ahead brick-wall limiter with a loudness meter: the last device on the master to set
loudness and keep peaks under a ceiling; also a safety limiter on buses.

## Signal flow

Input → `Gain` (drives into the limiter) → detector (`SC HP` keeps bass from over-triggering,
`StereoLink`) → gain reduction with `Lookahead`, `Release` or `AutoRelease`, voiced by `Character`
→ `Ceiling` (dBTP when `True Peak` is on) → output; `Delta` plays only what is removed. The
loudness meter compares integrated LUFS with `Target`.

## Parameters that matter

No values in units: set raw parameters with `set_device_params` raw edits. `Ceiling` −12..0,
`Gain` −12..+24 dB, `Release` 1..1000 ms, `Lookahead` 0..10 ms, `StereoLink` 0..100 %, `SC HP`
20..500 Hz, `Target` −30..−5 LUFS.

## Recipes

- **Streaming master**: Ceiling −1 with True Peak on, raise Gain until integrated loudness is near
  −14 LUFS (Target −14) with average reduction at most 2–3 dB, AutoRelease on.
- **Loud club master**: Ceiling −0.3…−1 dBTP, Gain for −8…−9 LUFS, but stop when transients flatten
  (watch `plrDb` and `clips`).
- **Check what you lose**: Delta on for a moment — you should hear only clicks of transients, not
  the music.

## Common mistakes

- Chasing loudness: more than 4–6 dB of reduction pumps and dulls the mix.
- True Peak off for streaming: inter-sample peaks clip after encoding.
- Judging loudness from a short loop: let it measure a whole chorus (`measuredSeconds`).

## What to check

- `get_device_state`: `reductionDb` now, `avgReductionDb` and `maxReductionDb` over 4 s,
  `maxReductionHoldDb`, `peakOutHoldDb` / `truePeakHoldDb`, `overShare`, `clips`, the release in
  use (`releaseMs`, `releaseMinMs`, `releaseMaxMs`), loudness (`momentaryLufs`, `shortTermLufs`,
  `integratedLufs`, `targetLufs`, `fromTargetLu`, `lraLu`, `plrDb`), `latencySamples`.
- Text ids: 0 = a one-line summary, 1 = the live reading, 2 = a guide to the parameter values and units.
- `run_device_action` id 0 resets the peaks (holds, max reduction, clip count, the 4 s window);
  id 1 resets the loudness (integrated, LRA, the 60 s window) and the peaks.
