---
name: nota-crush
description: How to use Nota Crush for bit and sample-rate reduction, aliasing, foldback and lo-fi grit.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [lofi, bitcrusher, distortion, digital]
targets:
  device: { family: audio, kind: 12, version: 1 }
---

# Nota Crush

## What it is for

Digital degradation: fewer bits (quantisation noise), lower sample rate (aliasing, metallic
tones), and folding distortion. Retro drums, crunchy synths, telephone-like vocals.

## Signal flow

Input → `Drive` → `Mode` (Digital / Analog / Fold) → bit reduction (`Bits`, `Dither`) → rate
reduction (`Rate`, `Jitter`, `Anti-Alias`) → `Noise Floor` → `Post Filter` → `DC Filter` → `Output`
(or `Auto Gain`) → `Dry/Wet`.

## Parameters that matter

All raw parameters are 0..1, set with `set_device_params` raw edits; text id 2 gives the bits
and rates each value means.

## Recipes

- **8-bit drums**: Bits about 8, Rate moderate, Post Filter open, Dry/Wet 0.5–0.7.
- **Aliasing lead**: Rate low, Anti-Alias off, Drive up.
- **Gentle grit**: Bits 10–12, Rate high, Dry/Wet 0.3.

## Common mistakes

- Very low bit depth at quiet levels: the signal disappears into steps; Drive it first.
- DC offset with Fold: enable `DC Filter`.

## What to check

- `get_device_state`: `mode`, `bits` and `levels` with `quantNoiseDb`, `rateHz`, `holdSamples` and
  `nyquistHz`, `driveDb`, `postFilterHz`, `thdNPercent`, `imagesDb` (aliasing above the Nyquist),
  `folds`, `autoGainDb`, peaks, RMS and `crestDb`, `spectrum` (when `spectrumValid`).
- Text ids: 0 = a one-line summary, 1 = the live reading, 2 = a guide to what each 0..1 value means.
- `run_device_action` id 0 resets the meters (peak holds and the spectrum average).
