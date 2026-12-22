---
name: nota-eq-8
description: How to shape tone with Nota EQ-8 — cuts, shelves and bells per band, mid/side and linear phase — and how to check the result.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [eq, mixing, mastering, tone]
targets:
  device: { family: audio, kind: 0, version: 1 }
---

# Nota EQ-8

## What it is for

An eight-band parametric EQ for corrective and creative tone shaping on any track, bus or the
master: high-pass rumble away, tame a resonance, add air, carve room for the vocal, or work on
mid and side separately.

## Signal flow

Input → eight bands in series (each on or off, with its own type, frequency, gain, Q, slope and
channel) → global `scalePercent` (scales every shelf and bell gain) → `outputDb` (with `autoGain`
compensating the level the bands add or remove) → output. The analyzer shows the input or output
spectrum (`analyzer` Pre / Post / Off). `phaseMode` picks Zero (minimum) / Natural / Linear phase;
Linear adds latency (`latencySamples`).

## Parameters that matter

- One band at a time: `set_device_params` with `part: "band"`, `partIndex` 1..8 and the band's
  values — `band[n].on`, `band[n].type` (Low cut, Low shelf, Bell, Notch, High shelf, High cut,
  Band pass, Tilt shelf, Flat tilt, All pass), `band[n].freqHz` (20..20000), `band[n].gainDb`
  (±30), `band[n].q` (0.025..40; 0.71 is flat on the cuts), `band[n].slope` (6..96 dB/oct on the
  cuts) and `band[n].channel` (Stereo, Mid, Side, Left, Right).
- Globals with `set_device_params` values: `scalePercent` (0..200 — 50 halves every boost and cut,
  a quick way to back off), `outputDb`, `autoGain`, `phaseMode`, `linearQuality`, `adaptiveQ`
  (narrows Q as gain grows, like analog EQs), `character` (Clean / Warm), `soloBand` (0 = off,
  1..8 listens to one band).
- `band[n].label` and `band[n].note` document what a band is for; they do not change the sound.

## Recipes

- **Clean low end**: a Low cut band at 30–40 Hz (`slope` 24) on everything that is not kick or
  bass; at 80–150 Hz on vocals, guitars and pads.
- **Find a resonance**: a narrow Bell (`q` 8–12, +10 dB), sweep `freqHz` with `soloBand` on that
  band, then turn the gain to −3…−6 dB at the ringing frequency and widen `q` to 4–6.
- **Air**: High shelf at 10–12 kHz, +1.5…+3 dB, `q` 0.7.
- **Mud**: Bell at 200–400 Hz, −2…−4 dB, `q` 1–1.5 on pads, guitars or the mix bus.
- **Mono-compatible lows on a bus**: a Low cut on the Side channel at 100–150 Hz.
- **Mastering**: small moves only (±1–2 dB), `phaseMode` Linear, `autoGain` on while comparing.

## Common mistakes

- Boosting instead of cutting: louder sounds better; compare with `autoGain` on.
- Steep Low cuts (48 dB/oct and up) on drums and bass ring near the corner; 12–24 is usually enough.
- Linear phase on drums smears transients (pre-ringing); keep Zero or Natural there.
- Forgetting `soloBand` on: the track then plays one band only.

## What to check

- `get_device_state` returns `bands` (each band's settings and the gain after Scale),
  `inputPeakDb` / `outputPeakDb`, `autoGainNowDb` and the 24-band `inputSpectrum` and
  `outputSpectrum` (when `spectrumValid` and audio runs).
- Text ids: 0 = a one-line summary, 1 = the live reading (in / out peaks, the auto gain in effect,
  CPU), 2 = a guide to the parameter layout and units.
- `run_device_action` id 0 resets the meters (the peaks and the spectrum averages).
