---
name: nota-orbit
description: How to make tremolo, auto-pan and offset-pan movement with Nota Orbit, free or synced to the song.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [modulation, tremolo, autopan, lfo, stereo]
targets:
  device: { family: audio, kind: 9, version: 1 }
---

# Nota Orbit

## What it is for

Amplitude movement from one LFO: tremolo (both channels together), auto-pan (opposite channels),
or anything in between. Keys, guitars, pads and chopped rhythmic effects.

## Signal flow

Input → per-channel gain from the LFO (`Waveform`, `Shape`; `Rate` free in Hz or `Sync` with a
`Division`; `Phase` between the channels — near 0° tremolo, near 180° auto-pan) scaled by `Amount`
→ `Mix` → output.

## Parameters that matter

Nine raw parameters, all 0..1, set with `set_device_params` raw edits: `Rate`, `Amount`,
`Waveform`, `Shape` (or glide on S&H), `Phase`, `Mix`, `Sync`, `Division`. Text id 2 has the
Division table and what each value means.

## Recipes

- **Classic amp tremolo**: Phase 0 (tremolo), Waveform sine, Rate 4–6 Hz, Amount 0.4–0.6.
- **Synced auto-pan**: Phase 0.5 (180°), Sync on, Division 1/4 or 1/8, Amount 0.6–0.8.
- **Choppy gate**: square Waveform, Sync on, Division 1/16, Amount 1.

## Common mistakes

- Free rate on a rhythmic part: it drifts against the beat; use Sync.
- Full-depth auto-pan on bass or kick: the low end jumps between speakers.

## What to check

- `get_device_state`: `mode` (tremolo / auto-pan / offset pan), `rateHz` and `periodMs`, `sync` and
  `division`, `phaseDeg`, `amount`, `floorDb`; live `gainLDb` / `gainRDb`, `pan` with `panMin` /
  `panMax`, `locked` (synced to the song), `bpm`, `barBeats`, peaks.
- Text ids: 0 = a one-line summary, 1 = the live reading, 2 = a guide incl. the Division table.
- `run_device_action` id 0 restarts the LFO (free run: from phase 0; synced while playing it stays
  locked to the bar); id 1 resets the meters.
