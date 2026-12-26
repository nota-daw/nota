---
name: nota-transient
description: How to make hits punchier or softer and tails shorter or longer with Nota Transient, at any level.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [transient, shaper, punch, attack, sustain, dynamics, drums]
targets:
  device: { family: audio, kind: 31, version: 1 }
---

# Nota Transient

## What it is for

A transient shaper: lift or soften the start of each hit (`Attack`) and lengthen or shorten what
follows it (`Sustain`). It has no threshold — it reads the shape of the sound, not its level, so a
quiet hit and a loud one change by the same amount. Typical uses: a punchier kick or snare, less
room on drums, a softer pick attack, a drum bus with more snap. No latency unless `Lookahead` is on.

## Signal flow

Key (this track, or another track routed with `set_device_sidechain`) → `Key HP` (with `Key Slope`
12 / 24 dB/oct) → detector (`Speed`, `Rise`, `Release`) → gain: `Attack` on onsets, `Sustain` on tails,
up to ±24 dB → applied to the whole signal (`Focus` Full) or only the band under / over `Split`
(Low / High) → `Gain` → `Clip` (soft clipper) → `Dry/Wet`. `Listen` plays the filtered key.
`Lookahead` delays all of it by 20 ms (reported as latency) so the attack ramp starts before each hit.

## Parameters that matter

Raw parameters are in their units, set with `set_device_params` raw edits:

- `Attack` −100…100 % (0 = untouched): + lifts the onset, − softens it.
- `Sustain` −100…100 %: + lengthens the tail (more room, more body), − shortens it.
- `Speed` 1…50 ms: how fast an onset has to rise to count as one. Short catches only sharp clicks;
  long shapes the whole front of a slow hit.
- `Release` 20…1000 ms: how long a tail is followed. Short for tight drums, long for rooms and keys.
- `Rise` 0…20 ms (0 = instant): how long the attack boost or cut takes to come in. Longer rounds
  the click into a thicker punch; with a negative `Attack` it lets the first click through.
- `Lookahead` 0 / 1: delays the sound 20 ms (the track reports it as latency and stays in time)
  and ramps the attack boost or cut in over `Rise` before each hit, so the whole hit gets it, first
  click included. It adds 20 ms when playing live through the track.
- `Focus` 0 Full / 1 Low / 2 High, `Split` 60…8000 Hz: shape only the lows or only the highs.
- `Key HP` 20 (off)…2000 Hz, `Key Slope` 0 = 12 / 1 = 24 dB/oct: keep low content from driving the
  detector. When the high-pass removes nearly all of the key, nothing is shaped.
- `Listen` 0 / 1, `Gain` −18…18 dB, `Clip` 0 / 1, `Dry/Wet` 0…100 %.

## Recipes

- **Punchier kick**: Attack +50…+70, Sustain −10, Speed 5–10 ms, Release 100–150 ms; Clip on if
  the peaks get too hot.
- **Tight snare / less room**: Sustain −40…−60, Release 150–250 ms; Attack a little up.
- **Softer pick or keys**: Attack −30…−50, Speed 3–8 ms.
- **Rounder punch**: Attack +50, Rise 5–10 ms: the boost swells in after the click.
- **Soften the very first click**: Attack −40, Lookahead on, Rise 5 ms.
- **Shape only the lows** (kick punch without harsher hats on a drum bus): Focus Low, Split
  120–200 Hz, Attack +50.
- **Key from another track**: `set_device_sidechain` with the drums as source shapes a bass or pad
  by the drum hits; Key HP keeps the kick out of it.

## Common mistakes

- Expecting a threshold: there is none; Attack and Sustain act on every hit.
- Attack up on a mix bus with Clip off: the peaks can pass full scale.
- Key HP high on a key that is mostly bass: the gate closes and nothing is shaped.

## What to check

- `get_device_state`: `attackGainDb` and `sustainGainDb` (what the shaper is doing now), `gainDb`,
  `mostBoostDb` / `mostCutDb` over the last second, `inputDb`, `outputDb`, `keyDb`, `externalKey`,
  `keySourceTrackId`, `clipping`, `focus`, `history` (the gain over the last second).
- Text ids: 0 = a one-line summary of the settings, 1 = the live reading.
