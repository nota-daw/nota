---
name: nota-fusion
description: How to morph two sounds in real time with Nota Fusion — route an AUX key, pick one of 15 algorithms and move the morph pad.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [morph, sidechain, spectral, sound-design]
targets:
  device: { family: audio, kind: 29, version: 1 }
---

# Nota Fusion

## What it is for

A real-time morphing effect: it combines the track's own audio (Input A) with another track routed
as its AUX sidechain, across 15 algorithms — Spectral, Weave, Braid, Pulse, Shape (smooth / crisp),
Harmonic, Resonate, Clear, Lattice, Fracture, Voice, Convolve, Mosaic, Transplant. Vocoder-like
voices, drums that play a pad's harmony, textures that cross-fade between sources.

## Signal flow

Input A (`A gain`) and AUX (`AUX gain`, routed with `set_device_sidechain`) → the `Algorithm`
(`Resolution`, `Detail`, `Gamma`, `Crest`, `Bleed`, `Ring`, transient handling, `Formant on` /
`Formant shift`) → the 2D morph pad (`Morph` and `X-fade`) → per-source and morph levels, cuts,
mutes and solos → `Limiter` → `Output` → `Dry/wet`.

## Parameters that matter

No profile: raw parameters (all 0..1) with `set_device_params` raw edits. Morph and X-fade control
the 2D morph pad; automate them for movement.

## Recipes

- **Talking synth**: Input A = a synth pad, AUX = a vocal, a Voice or Spectral algorithm, Morph toward AUX.
- **Rhythmic pad**: AUX = drums, Pulse or Shape, so the pad follows the drum envelope.
- **Hybrid impact**: Convolve with a short percussive AUX.

## Common mistakes

- No AUX routed: there is nothing to morph with; route a key track first.
- Both sources at very different levels: balance `A gain` and `AUX gain` before judging.

## What to check

- `get_device_state` raw true gives the values; text ids show what the device reports. No
  numbered commands.
