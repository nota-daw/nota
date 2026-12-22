---
name: nota-eq-3
description: How to use Nota EQ-3 as a DJ isolator — band gains, kills and crossovers — for mixes, transitions and quick tone moves.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [eq, dj, isolator, transitions]
targets:
  device: { family: audio, kind: 16, version: 1 }
---

# Nota EQ-3

## What it is for

A three-band DJ isolator: Low, Mid and High split by two Linkwitz-Riley crossovers, each band with
a fader and a kill. Bass swaps in transitions, filter-free breakdowns, quick broad tone moves.

## Signal flow

Input → crossovers at `lowMidHz` and `midHighHz` (`slope` 24 or 48 dB/oct) → three bands
(`lowDb` / `midDb` / `highDb`, `lowKill` / `midKill` / `highKill`) → summed → `outputDb`.

## Parameters that matter

- `set_device_params` values: `lowDb`, `midDb`, `highDb` within the fader `range` ("Isolator"
  −24…+6 dB, "Classic" ±15 dB); kills remove a band outright (a gain move does not un-kill it —
  pass the kill false); `lowMidHz` 50..2000 and `midHighHz` 500..18000 (low/mid stays at most
  half of mid/high); `slope`; `outputDb` ±24.
- Each change records like a hand edit, so it lands in automation while recording.

## Recipes

- **Bass swap**: on the incoming track `lowKill` true; on the beat of the drop set it false while
  setting `lowKill` true on the outgoing track.
- **Breakdown thinning**: `lowDb` −24 and `highDb` −6 for 8 bars, back to 0 on the drop.
- **Warmer mix**: `highDb` −2, `lowDb` +1.

## Common mistakes

- Expecting a gain move to undo a kill.
- Classic range on new projects: Isolator cuts deeper and boosts less, the DJ convention.

## What to check

- `get_device_state`: `range` with `minGainDb` / `maxGainDb`, `lowMidHz`, `midHighHz`,
  `slopeDbPerOct`, `bands` (gain, kill, level after the gain, gain in effect now), peaks and the
  `spectrum`.
- Text ids: 0 = a one-line summary, 1 = the live reading, 2 = a guide to what each 0..1 value means.
- `run_device_action` id 0 resets the meters (peaks and the spectrum average).
