---
name: nota-chamber
description: How to use Nota Chamber — convolution with built-in or your own impulse responses blended with an algorithmic tail, shimmer and ducking.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [reverb, convolution, impulse-response, shimmer, space]
targets:
  device: { family: audio, kind: 20, version: 1 }
---

# Nota Chamber

## What it is for

A hybrid reverb: a convolution engine (real spaces from impulse responses — built-in or a user IR
file) blended with an algorithmic tail, plus shimmer, a wet EQ and ducking. Realistic rooms for
acoustic sources, cabinet or speaker IRs, and lush shimmering ambiences.

## Signal flow

Input → convolution (`Conv On`, `IR` selects the impulse, `IR Start`, `IR Attack`, `IR Decay`,
`IR Size`, `IR Reverse`, `IR True Stereo`, `Conv Predelay` / `Conv Sync`) and algorithmic tail
(`Algo On`, `Algo Mode`, `Algo Decay`, `Algo Size`, `Algo Diffusion`, `Algo Damping`, `Algo
Predelay`, low / high decay, `Algo Vintage`, `Mod Rate` / `Mod Depth`), combined by `Routing` and
`Blend` → shimmer (`Shimmer Amount`, `Shimmer Pitch`, `Shimmer Feedback`) → wet EQ (`EQ Low Cut`,
`EQ Low Gain`, `EQ High Shelf`, `EQ High Cut`, `EQ Position`) → ducking (`Duck Amount`, `Duck
Release`) → `Width`, `Bass Mono` → `Dry/Wet` / `Dry Level` / `Wet Only` → `Output`.

## Parameters that matter

No profile: raw parameters (all 0..1) with `set_device_params` raw edits. The `IR` parameter
selects built-in entry round(value × 16); 1.0 selects the loaded user IR. Load a user IR (WAV /
FLAC / MP3; mono, stereo or 4-channel true stereo) with `load_device_file`.

## Recipes

- **Real room for drums or acoustic guitar**: Conv On, Algo off, a room IR, Dry/Wet 15–25 %.
- **Ambient shimmer**: Algo On with long decay, Shimmer Amount up with an octave pitch, Duck Amount
  medium so the tail swells between phrases.
- **Speaker or cab simulation**: load the IR, Algo off, Wet Only on, IR Decay full.

## Common mistakes

- Long IRs on fast material: clutter; shorten with `IR Decay`.
- Leaving Zero Latency off on a live input: noticeable delay.

## What to check

- Text ids: 0 = current IR name, 1 = its category, 2 = the loaded user IR's name, 10 = the built-in
  IR list (name, category, seconds per line; the IR param selects entry round(v × 16), 1.0 = the
  user IR). No numbered commands.
