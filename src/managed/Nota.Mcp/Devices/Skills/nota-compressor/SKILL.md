---
name: nota-compressor
description: How to set Nota Compressor for control, punch, glue or sidechain ducking, and how to read its gain reduction.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [dynamics, compressor, sidechain, mixing]
targets:
  device: { family: audio, kind: 1, version: 1 }
---

# Nota Compressor

## What it is for

Evening out a performance, adding punch to drums, gluing a bus, or ducking one track under
another with an external sidechain key.

## Signal flow

Input → detector (the track itself or the external key, through the key filters `SC HP` / `SC LP`
/ `SC Q` and `SC Gain`) → gain computer (`Thresh`, `Ratio`, `Knee`, `Range`) → envelope (`Attack`,
`Hold`, `Release`, or auto-release; voiced by `Character`) → gain → `Makeup` / auto gain → `Mix`
(parallel compression) → output. `Lookahead` delays the audio so the detector sees peaks early.

## Parameters that matter

It has no values in units: set its raw parameters with `set_device_params` raw edits (index or
name from `describe_device`), each in its own range.

- `Thresh` −60..0 dB and `Ratio` 1..20: where and how hard it compresses.
- `Attack` 0.1..100 ms, `Release` 5..1000 ms, `Hold` 0..500 ms; `AutoRelease` on lets the program
  set the release.
- `Knee` 0..24 dB (soft knees sound gentler), `Range` 0..48 dB (the most it will reduce).
- `Makeup` 0..24 dB or `AutoGain`; `Mix` 0..100 % for parallel compression.
- `Detection` (peak / RMS styles), `Character` (voicings), `Stereo Link`.
- Sidechain: route a key track to the device (`set_device_sidechain`), keep `External Key` on;
  `SC HP` (20..2000 Hz) keeps bass from pumping the detector; `SC Listen` lets you hear the key.

## Recipes

- **Vocal control**: Ratio 3–4, Attack 5–10 ms, Release 60–120 ms, Thresh so the reduction peaks
  at 4–6 dB on loud words, Knee 6.
- **Drum punch**: Ratio 4, Attack 20–30 ms (lets the transient through), Release 80–150 ms, 3–6 dB
  of reduction.
- **Bus glue**: Ratio 2, Attack 30 ms, AutoRelease on, 1–2 dB of reduction, Mix 100.
- **Parallel (New York) drums**: Ratio 8–10, fast Attack, 10+ dB of reduction, Mix 30–50.
- **Kick ducks the bass**: key = kick track, Ratio 4–6, Attack 0.1–1 ms, Release 80–150 ms timed
  to the groove, Thresh for 4–8 dB of reduction on each kick.

## Common mistakes

- Judging louder as better: match the level with `Makeup` before comparing.
- Release so short the gain flutters with the bass waveform (distortion on low notes).
- Too fast an attack on drums flattens the hit; too slow on vocals lets peaks through.
- Sidechain without `SC HP`: the low end drives the detector and everything pumps.

## What to check

- `get_device_state`: `gainReductionDb` now, `deepestReductionLast2sDb`, `hitsLast2s`,
  `inputPeakDb` / `inputRmsDb` and `outputPeakDb` / `outputRmsDb`, `keyPeakDb` (compare it with
  the threshold), `externalKey`, the effective `attackMs` / `releaseMs`, `latencySamples`.
- Text id 0 = a one-line summary (character, threshold, ratio, knee, attack / release, detector,
  range, mix, the reduction now, external key / unlinked / Listen). No numbered commands.
- Live values move only while audio runs.
