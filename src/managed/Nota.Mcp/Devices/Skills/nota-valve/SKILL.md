---
name: nota-valve
description: How to get clean, crunch, lead or bass amp tones from Nota Valve, including cabinet and mic, and how to read its distortion.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [distortion, amp, guitar, bass, saturation]
targets:
  device: { family: audio, kind: 6, version: 1 }
---

# Nota Valve

## What it is for

A guitar and bass amp: preamp models from clean to heavy, a tone stack, a cabinet with a
microphone, a gate and an optional auto-compensation of the level. Also useful as gritty
saturation on synths, drums and vocals.

## Signal flow

Input → `Gate` → preamp (`Model`: Clean, Boost, Blues, Rock, Lead, Heavy, Bass; `Gain`, `Bright`,
`Deep`, `Even Only`) → tone stack (`Bass`, `Middle` at `Mid Freq`, `Treble`, `Presence`) → cabinet
(`Cab On`, `Cabinet`, `Mic`, `Axis`, `Mic Distance`, `Mic Position`) → `Low Cut` / `High Cut` →
`Output` (or `Auto Comp`) → `Mix` → output. `Oversampling` reduces aliasing at high gain.

## Parameters that matter

No values in units: set raw parameters with `set_device_params` raw edits. `Gain`, `Bass`,
`Middle`, `Treble`, `Presence` and `Output` run 0..10 like amp knobs. `Model` takes integers 0..6
(Clean, Boost, Blues, Rock, Lead, Heavy, Bass), `Cabinet` 0..4 and `Mic` 0..2; the rest are 0..1
(text id 2 says what each value means).

## Recipes

- **Clean with sparkle**: Model Clean, Gain 2–3, Bright on, Treble 6, cab on, mic on-axis.
- **Blues crunch**: Model Blues, Gain 5–6, Middle 6–7, Presence 5.
- **Modern lead**: Model Lead, Gain 7–8, Middle 4, Gate on, Oversampling on.
- **Bass grit**: Model Bass, Gain 4, Deep on, Mix 0.5 to keep the clean low end.
- **Lo-fi drums**: Model Rock, Gain 4, cab on, Mix 0.3–0.5.

## Common mistakes

- High gain without the gate on a noisy DI: hiss and hum swell between notes.
- No cabinet on a distorted guitar: fizzy, harsh top end.
- Judging gain with the level rising: turn `Auto Comp` on to compare at equal loudness.

## What to check

- `get_device_state`: `thdPercent` with `harmonicsDb` (2nd…7th, relative to the fundamental) at
  `testLevelDb`, `aliasingDb`, effective `drive`, `gateOpen` and `gateThresholdDb`, `autoCompDb`,
  `midHz`, `cabLossAt4kDb` and `micDistanceCm`, plus `inputPeakDb` / `outputPeakDb`.
- Text ids: 0 = a one-line summary, 1 = the live reading (peaks, THD, aliasing, drive, gate,
  auto-comp, the cab's loss at 4 kHz), 2 = a guide to the parameter values and units.
- `run_device_action` id 0 resets the amp (clears the filters, the gate and the auto-comp).
