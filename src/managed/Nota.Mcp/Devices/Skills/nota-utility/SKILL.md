---
name: nota-utility
description: How to use Nota Utility for gain staging, stereo width, mono bass, phase, level matching and loudness metering.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [utility, gain, stereo, metering, loudness]
targets:
  device: { family: audio, kind: 4, version: 1 }
---

# Nota Utility

## What it is for

Gain staging, balance, stereo width and mono-below, phase inversion, channel routing (L/R/M/S
swaps), matching a processed signal back to its input level, a true-peak safety limit, and
metering: loudness, peaks, correlation and width.

## Signal flow

Input → `Channel Mode` (routing) → `Invert L` / `Invert R` → `Width` (with `Width Mode`, the L/R or
M/S law) and `Mono Below` `Mono Freq` (slope `Mono Slope`) → `Balance` → `Gain` (or the `Auto Match`
ride) → `TP Limit` at `TP Ceiling` → `Mute` → output. The meter (`Meter`: LUFS-S, Peak or RMS)
reads input and output.

## Parameters that matter

No values in units: set raw parameters with `set_device_params` raw edits.

- `Gain` −24..+24 dB, `Balance` −1..+1.
- `Width` 0..400 % (0 = mono, 100 = as is), `Mono Below` on with `Mono Freq` 20..2000 Hz.
- `Auto Match` with `Match To` (0 = the input's level, 1 = `Target` −36..0 in the meter's unit).
- `TP Limit` with `TP Ceiling` −6..0 dBTP.

## Recipes

- **Gain staging**: put Utility first on a track and set `Gain` so the input peaks around −12…−6
  dBFS before the rest of the chain.
- **Mono bass**: `Mono Below` on, `Mono Freq` 100–150 Hz on the master or bass bus.
- **Fair A/B after processing**: Utility last in the chain, `Auto Match` on (Match To = input),
  or run action id 0 once to match the gain and leave it.
- **Check the mix in mono**: `Width` 0 for a moment; anything that vanishes has a phase problem.
- **Fix a flipped mic**: `Invert L` and `Invert R` both on.

## Common mistakes

- Widening above 150 % on a full mix: mono compatibility collapses (watch `correlation`).
- Comparing loud against quiet: use the match instead of ears alone.
- Leaving `Mute` or `Width` 0 on after a check.

## What to check

- `get_device_state`: `inLevel` / `outLevel` and `deltaDb` in the `meter`'s unit,
  `inLufsShort` / `outLufsShort`, peaks and RMS, `truePeakDb`, `correlation` (−1..+1; below 0
  means phase trouble), `widthPercent` against `configuredWidthPercent`, `energyBalanceDb`,
  `autoMatchDb`, `limiterDb`.
- Text ids: 0 = a one-line summary, 1 = the live reading, 2 = a guide to the parameter values and units.
- `run_device_action` id 0 = gain match once (moves Gain so the output meets the reference over the
  last 3 s); id 1 resets the meters (level history, holds and the auto-match ride).
