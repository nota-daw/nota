---
name: nota-twin
description: How to read and shape Nota Twin — a 12-voice analog poly with an A and B side to every control, Morph between them, and two parts.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [instrument, synth, analog, morph, poly]
targets:
  device: { family: instrument, kind: 18, version: 1 }
---

# Nota Twin

## What it is for

A 12-voice analog-style poly synth where every sound control has a side A and a side B; Morph
sweeps between them. Two parts, Lower and Upper, layer or split the keyboard. Evolving pads,
brass, poly leads and keyboard splits (bass below, chords above).

## Signal flow

Per part (Lower / Upper; layout Single, Layer or Split at the split key, with a voice share) →
oscillators, filter, envelopes and LFOs, each control interpolated between its A and B values by
the morph position → the modulation matrix (source → destination, depth on A and on B) → out.

## Parameters that matter

No values in units: read with `get_device_state` (options `part` "lo" or "up" picks the part)
and set with `set_device_params` raw edits by the stable ids the `guide` lists. Morph is the most
expressive single control — automate it.

## Recipes

- **Evolving pad**: side A dark and slow, side B bright with more resonance; automate Morph over 8 bars.
- **Split**: Split layout, bass patch on Lower, chords on Upper, split key around C3.
- **Layered brass**: Layer, Upper slightly detuned from Lower.

## Common mistakes

- Editing one side and hearing nothing: Morph sits fully on the other side; check where
  `morphPercent` is and which controls differ between A and B.
- Reading the wrong part: pass the `part` option.

## What to check

- `get_device_state`: `summary`, `parts` (layout, split key, voice share, the part the sequencer
  plays), `morphPercent`, `voiceMode`, `voices`, `activeVoices`, `sound` (main controls with both
  sides' values and whether the morph moves them), `routes` (the matrix), `guide` (ids for raw
  id edits).
