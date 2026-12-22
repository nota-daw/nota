---
name: nota-reverb
description: How to place sounds in a space with Nota Reverb — size, decay, pre-delay, damping and a send setup that keeps the mix clear.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [reverb, space, ambience, mixing]
targets:
  device: { family: audio, kind: 2, version: 1 }
---

# Nota Reverb

## What it is for

An algorithmic reverb for rooms, halls and plates: putting a dry recording in a space, gluing
parts with a shared ambience on a return track, long tails and frozen pads.

## Signal flow

Input → `Pre-Delay` → early reflections (`Early Refl`) → tail (`Algorithm`, `Size`, `Decay`,
`Diffusion`, `HF Damp`, modulation `Mod Rate` / `Mod Depth` with `Mod on Tail`, `Vintage`) → wet
EQ (`Low Cut`, `High Cut`), `Width`, `Bass Mono` → `Dry/Wet` with `Dry Level` (or `Wet Only` on a
return) → `Output`. `Freeze` holds the tail.

## Parameters that matter

No profile: set raw parameters (all 0..1) with `set_device_params` raw edits; the one-line summary
(text id 0) shows the algorithm, RT60 and pre-delay the values make.

## Recipes

- **Shared room on a return**: Reverb on a return track with `Wet Only` on, sends from the tracks;
  Size medium, Decay about 1–1.5 s, Pre-Delay 10–20 ms, Low Cut around 200–300 Hz.
- **Vocal plate**: Pre-Delay 30–60 ms (keeps the words clear), Decay 1.5–2.5 s, High Cut to taste.
- **Huge ambient tail**: Size and Decay high, Mod Depth up, Dry/Wet low on the track or on a return.
- **Frozen pad**: play a chord, Freeze on, mute the source.

## Common mistakes

- Reverb on every track as an insert: a washed-out mix; use one or two returns.
- No low cut on the reverb: the lows build up into mud.
- Long decay on fast parts: tails blur the rhythm; shorten Decay or duck the return.

## What to check

- Text id 0 = a one-line summary (algorithm, RT60, pre-delay, diffusion, mix, early reflections /
  vintage, or that the tail is frozen). No profile readouts: `get_device_state` raw true gives
  the values.
- `run_device_action` id 0 kills the tail (empties the reverb's buffers, so whatever is still
  ringing — or frozen — stops).
