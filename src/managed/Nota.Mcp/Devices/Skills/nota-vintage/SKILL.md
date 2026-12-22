---
name: nota-vintage
description: How to age a sound with Nota Vintage — vinyl, cassette, reel, VHS, tube or analog character with wow, flutter, noise and wear.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [lofi, saturation, tape, vinyl, character]
targets:
  device: { family: audio, kind: 8, version: 1 }
---

# Nota Vintage

## What it is for

Lo-fi and analog character: tape and vinyl saturation, pitch wobble (wow and flutter), hiss,
crackle and wear. On a whole loop, a drum bus, keys or a vocal for a dusty, warm or broken feel.

## Signal flow

Input → saturation (`Character`: Vinyl, Cassette, Reel, VHS, Tube, Analog; `Mode`, `Drive`,
`Even Only`, `Output Stage`) → tone (`Tone`, `Tone Model`, `Tone Low`, `Tone High`) → pitch
wobble (`Wow` at `Wow Rate` or `Wow Sync`, `Flutter` at `Flutter Rate`, `Stereo Drift`) → noise
(`Noise` with `Hiss HP`, `Crackle`, `Wear`, `Wear Follow`) → `Output` (or `Auto Comp`) → `Mix`.
`Oversampling` cleans up heavy drive.

## Parameters that matter

No values in units: every raw parameter is 0..1, set with `set_device_params` raw edits. Read text
id 2 for what each value means.

## Recipes

- **Subtle tape warmth**: Character Reel, Drive 0.3, Wow and Flutter low (0.1), Noise 0, Crackle 0.
- **Dusty sample**: Character Vinyl, Crackle 0.4–0.6, Noise 0.2, Tone darker, Wear 0.3.
- **Warbly cassette**: Character Cassette, Wow 0.5–0.7, Flutter 0.3, Tone darker.
- **Parallel grit**: Mix 0.3–0.5 with heavy Drive.

## Common mistakes

- Wow on bass or tuned leads: the pitch drift sounds out of tune against the track.
- Noise and crackle on every track: the noise adds up across the mix; put it on one bus.
- Level jumps when changing Drive: use `Auto Comp` while comparing.

## What to check

- `get_device_state`: `character`, `thdPercent` with `harmonicsDb` at `testLevelDb`, `asymmetry`
  (even harmonics), `wowCents` / `wowHz`, `flutterCents` / `flutterHz`, the pitch range over ~4 s
  (`pitchMinCentsLast4s`, `pitchMaxCentsLast4s`), `bandLimitHz`, `hissDbfs`, `autoCompDb`,
  `tapeDelayMs`, peaks.
- Text ids: 0 = a one-line summary, 1 = the live reading, 2 = a guide to what each 0..1 value means.
- `run_device_action` id 0 resets the wear (restarts wow and flutter at phase zero, silences a ringing crackle).
