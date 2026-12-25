---
name: nota-phaser
description: How to get classic and modern phasing from Nota Phaser — stages, sweep range, feedback and sync — and what to listen for.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [modulation, phaser, lfo]
targets:
  device: { family: audio, kind: 24, version: 1 }
---

# Nota Phaser

## What it is for

A chain of all-pass stages swept by an LFO, making moving notches: the swirl on electric pianos,
guitars and pads, slow sweeps on drums, resonant whistles at high feedback.

## Signal flow

Input → `stages` all-pass stages (2, 4, 6, 8 or 12; notches = stages / 2) swept around `centerHz`
by ± `depthOctaves` with the LFO (`waveform`, `rateHz` or `sync` + `division`, `stereoDeg`) →
feedback (`feedbackPercent`) → `mixPercent` (50 = the deepest notches).

## Parameters that matter

`set_device_params` values: `stages`, `waveform`, `rateHz` 0.02..8 (sets free run), `division`
(sets Sync), `sync`, `stereoDeg` 0..180, `centerHz` 50..5000, `depthOctaves` 0..3,
`feedbackPercent` −95..+95 (positive sharpens the peaks, negative widens the notches, past ±85 it
whistles), `mixPercent`.

## Recipes

- **Classic 4-stage swirl on keys**: `stages` 4, `rateHz` 0.5, `centerHz` 800, `depthOctaves` 2,
  `feedbackPercent` 30, `mixPercent` 50.
- **Slow synced sweep on a pad**: `stages` 8, `sync` true, `division` "4/1", `depthOctaves` 2.5.
- **Wide stereo phasing**: `stereoDeg` 90–180.
- **Resonant whistle**: `feedbackPercent` 80–90, `stages` 12 — use sparingly.

## Common mistakes

- Center too low with high depth on bass: the notches hollow out the low end.
- Mix at 100: the notches disappear (only the phase shift remains, a vibrato).

## What to check

- `get_device_state`: `stages` and `notches`, `mode`, the corner sweep (`fcMinHz`, `fcMaxHz`, live
  `fcLHz` / `fcRHz`), `notchHz` with `notchMinHz` / `notchMaxHz`, `nullDb`, `peakDb`, `locked`,
  `bpm`, output peaks.
- Text ids: 0 = a one-line summary, 1 = the live reading, 2 = a guide to the parameter values.
- `run_device_action` id 0 restarts the LFO (free run: from phase 0), id 1 clears the all-pass
  stages (stops a whistling loop), id 2 resets the meters.
