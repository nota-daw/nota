---
name: nota-shutter
description: How to gate noise, tighten drums, duck from a key and play rhythmic gate patterns with Nota Shutter.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [gate, ducker, sidechain, dynamics, rhythm]
targets:
  device: { family: audio, kind: 19, version: 1 }
---

# Nota Shutter

## What it is for

A noise gate and ducker: silence hiss and spill between notes, tighten tom and snare tails, duck
a pad from the kick, or chop a sound with a stepped pattern (trance gate).

## Signal flow

Input (or the external key, `External Key`) → detector filter (`Det Filter`, `Det HP`, `Det LP`)
→ open / close by `Threshold` and `Return` (hysteresis) → envelope (`Attack`, `Hold`, `Release`,
`Shape`, `Retrigger`, `Lookahead`) → gain down to `Floor`; `Flip` turns the gate into a ducker
(Duck). The Pattern section (`Pattern Target` Off / Volume / Map, `Pattern Rate` or `Pattern Sync`,
`Pattern Steps`, `Pattern Depth`, `Pattern Smooth`, `Pattern Swing`, steps `Step 1` … `Step 32`)
applies a rhythmic gain. `Listen` plays the detector signal.

## Parameters that matter

All raw parameters are 0..1, set with `set_device_params` raw edits; text id 2 says what each value
means (threshold in dB, times in ms). Route a key with `set_device_sidechain`.

## Recipes

- **Clean a noisy vocal**: Threshold just above the noise between phrases, Return a few dB, Attack
  fast, Hold 20–50 ms, Release 100–200 ms, Floor −20…−30 dB (not full silence).
- **Tight toms**: Det HP up to ignore kick spill, Hold short, Release to taste.
- **Kick ducks the pad**: Flip on (Duck), key = kick track, fast Attack, Release with the groove.
- **Trance gate**: Pattern Target Volume, Pattern Sync on, 16 steps, edit Step 1..16 on/off.

## Common mistakes

- Floor at −∞ on ambience: the gating is obvious; raise Floor.
- No hysteresis (Return 0): the gate chatters around the threshold.
- Key routed but External Key off.

## What to check

- `get_device_state`: `mode`, `state`, `gain`, `reductionDb` / `peakReductionDb`, `inputDb`,
  `outputDb`, `detectorDb` and `keyDb` (compare with `thresholdDb` and `closeDb`), `externalKey`,
  `keySourceTrackId`, `openShare`, `openingsLastBar`, `history`; pattern: `pattern`, `patternStep`
  of `patternSteps`, `patternValue`.
- Text ids: 0 = a one-line summary, 1 = the live reading, 2 = a guide to what each 0..1 value means.
- `run_device_action` id 0 resets the meters; id 1 sets the history window (intArg 0 = 250 ms,
  1 = 1 s, 2 = 4 s).
