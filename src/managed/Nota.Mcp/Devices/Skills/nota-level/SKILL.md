---
name: nota-level
description: How to ride a track or bus to a loudness target with Nota Level, follow a reference track, and match levels once.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [loudness, lufs, leveler, gain, podcast]
targets:
  device: { family: audio, kind: 18, version: 1 }
---

# Nota Level

## What it is for

A loudness leveler: it rides the gain so a voice, a podcast, a stem or a bus sits at a LUFS
target — or at the loudness of a reference track — with a true-peak-safe limiter after it.

## Signal flow

Input → loudness measurement on the `scale` (Momentary 400 ms, ShortTerm 3 s, Integrated 12 s)
over `windowSeconds` → correction toward `targetLufs` (or the `referenceTrackId`'s loudness),
gliding by `response`, limited to `maxGainDb` → `trimDb` → true-peak limiter (`truePeakSafe`,
`ceilingDbtp`) → output. In `mode` "Manual" it holds `manualGainDb`.

## Parameters that matter

`set_device_params` values: `mode` ("Auto" / "Manual"), `targetLufs` −36..0 (−14 streaming, −16
podcast, −23 EBU R128, −24 ATSC), `scale`, `response` ("Fast" / "Slow"), `windowSeconds` 0.4..10,
`maxGainDb` 0..24, `trimDb` ±12, `manualGainDb` ±24, `truePeakSafe`, `ceilingDbtp` −6..0,
`referenceTrackId` (−1 = none). The `match` action switches to Manual with the gain set to the
measured distance to the target.

## Recipes

- **Podcast voice**: Auto, `targetLufs` −16, `scale` "ShortTerm", `response` "Slow",
  `maxGainDb` 12, `truePeakSafe` true at −1 dBTP.
- **Even out a stem**: Auto, ShortTerm, `windowSeconds` 3, `maxGainDb` 6.
- **Match a reference**: route the reference track as its sidechain (`referenceTrackId`), Auto.
- **One-shot fix**: play the part, then `match` — the gain stays put afterwards.

## Common mistakes

- Running `match` before audio was measured (`primed` false): nothing to match yet.
- Fast response on music: audible pumping; Slow with a longer window is smoother.
- Leveling before a compressor that then changes the level again; level last.

## What to check

- `get_device_state`: `mode`, `state`, `targetInEffectLufs`, `inputLufs` / `outputLufs` (and
  momentary, short-term), `deltaLu`, `correctionDb`, `appliedDb` / `wantedDb`, `limiterDb`,
  `truePeakDbtp`, `correlation`, `heldBy`, `primed`, `silent`, `latencySamples`.
- Text ids: 0 = a one-line summary, 1 = the live reading, 2 = a guide to what each 0..1 value means.
- `run_device_action` id 0 restarts the measurement from the loudness now; id 1 = MATCH (same as
  the `match` action).
