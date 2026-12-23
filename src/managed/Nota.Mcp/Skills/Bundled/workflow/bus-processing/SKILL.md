---
name: bus-processing
description: How to process group buses and the mix bus in Nota - glue compression, parallel compression, bus EQ and saturation, and low-end control - with starting settings.
kind: workflow
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [bus, glue, parallel-compression, mixing, groups]
---

# Bus Processing

Processing on a group of tracks makes them behave as one: drums that hit together, a
music bus that sits behind the vocal, a mix that holds together.

## What it is for

- Drum, music, vocal and effects groups.
- The mix bus, gently, before mastering.

## Recipes

### Glue compression (drums, music, mix bus)

`nota-compressor` on the group:
- `nota-compressor.Ratio` 2:1 to 4:1, `nota-compressor.Attack` 10–30 ms (lets transients
  through), `nota-compressor.Release` auto or timed to the groove (`nota-compressor.AutoRelease`);
- `nota-compressor.Thresh` for 1–3 dB of reduction (`gainReductionDb`);
- `nota-compressor.SC HP` around 80–120 Hz, so the kick and bass do not drive all the pumping;
- `nota-compressor.Makeup` to match the bypassed level.

### Parallel compression (drums, vocals)

Squash hard and blend underneath: `nota-compressor` with a high ratio, fast attack and
8–15 dB of reduction, then `nota-compressor.Mix` 20–40 %. Or send to a return track with
the compressor at 100 % and blend with the return's fader.

### Bus EQ

`nota-eq-8` with broad moves only: a gentle shelf to tilt the group, a cut where the group
masks the vocal (often 1–4 kHz on music buses). Use a dynamic cut instead with
`nota-dynamic-eq` (`nota-dynamic-eq.band[1].mode`, `nota-dynamic-eq.band[1].key` from the
vocal) so the music ducks only when the vocal sings.

### Bus saturation

`nota-vintage` or `nota-valve` at low drive for density: listen at matched level
(`nota-vintage.Auto Comp`, `nota-valve.Auto Comp`).

### Low-end control

`nota-utility` on the mix bus with `nota-utility.Mono Below` on and
`nota-utility.Mono Freq` 100–150 Hz keeps bass and kick mono-safe.

## Common mistakes

- **Too much mix-bus compression:** more than 2–3 dB flattens the mix and fights mastering.
- **Fast attack on glue:** it removes the punch the bus should keep.
- **Processing the effects return bus with the dry tracks:** keep returns on their own group.

## What to check

- `nota-compressor` state: `gainReductionDb`, `deepestReductionLast2sDb`, `hitsLast2s`.
- Level in equals level out on every bus device.
- The mix in mono (`nota-utility.Channel Mode`) still balanced.
