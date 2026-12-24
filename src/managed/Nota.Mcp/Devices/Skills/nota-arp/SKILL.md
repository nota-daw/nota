---
name: nota-arp
description: How to program Nota Arp — order, rate, octaves, swing and the 16-step Groove lanes — for basslines, plucks and evolving patterns.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [midi, arpeggiator, pattern, sequencer]
targets:
  device: { family: midi, kind: 0, version: 1 }
---

# Nota Arp

## What it is for

An arpeggiator with a 16-step Groove: it turns held chords into patterns, with per-step velocity,
length, chance, ratchets, transposition and mutes. Synth plucks, trance and house basslines,
evolving pads.

## Signal flow

Held notes (`hold` keeps them) → `order` (up, down, up-down, down-up, converge, diverge, random,
chord, as-played) over `octaves` (`octaveMode`) → timing (`rate` synced, or `freeMs` free;
`swingPercent`, `gatePercent`) → the Groove lanes per step (`steps` long, played by `loopMode`) →
`transpose` → out. `retrig` restarts the pattern on a new note or every bar.

## Parameters that matter

- Globals (`set_device_params` values): `order`, `rate` (1/1 … 1/32, 1/8T, 1/16T), `freeMs`,
  `gatePercent` 0..200, `swingPercent` 0..50, `velAmtPercent` (how much the velocity lane shapes
  velocity), `octaves` 1..8, `octaveMode`, `retrig` (off / note / beat), `hold`, `transpose`
  ±24, `steps` 1..16, `loopMode`.
- A whole lane at once: `part: "lane"`, `partIndex` the lane name (velocity, length, chance,
  ratchet, transpose, on, cc) and `lane[velocity].values` up to 16 numbers from step 1.
- One step across lanes: `part: "step"`, `partIndex` 1..16 — `step[n].velocity`, `step[n].length`,
  `step[n].chance`, `step[n].ratchet`, `step[n].transpose`, `step[n].on`.
- The `restart` action restarts the pattern from step 1.

## Recipes

- **Rolling house bass**: `order` "up", `rate` "1/16", `octaves` 1, `gatePercent` 50, accents
  via the velocity lane (100, 60, 80, 60 …), `swingPercent` 10–20.
- **Trance pluck**: `rate` "1/16", `octaves` 2, `order` "up-down", `gatePercent` 30.
- **Evolving pattern**: chance lane 100, 70, 100, 50 …, a ratchet of 2–3 on a couple of steps.
- **Octave jumps**: transpose lane 0, 0, 12, 0, … on an 8-step pattern.

## Common mistakes

- Nothing plays: the Arp needs notes coming in (a clip or live input) — or `hold` with a chord.
- `velAmtPercent` 0: the velocity lane has no effect.
- Swing on a triplet rate sounds lopsided.

## What to check

- `get_device_state`: the globals plus `lanes` (the 16-step Groove), `currentStep` (−1 when idle),
  `chord` (what it is playing), `running`.
