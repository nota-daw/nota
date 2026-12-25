---
name: nota-dynamic-eq
description: How to use Nota Dynamic EQ-8 to tame harshness, de-ess, control boom and duck frequencies from a key track.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [eq, dynamics, deesser, mixing, sidechain]
targets:
  device: { family: audio, kind: 13, version: 1 }
---

# Nota Dynamic EQ-8

## What it is for

An eight-band EQ where each band can move only when the level in its band crosses a threshold:
de-essing, taming a resonance that appears only on loud notes, controlling boom, or cutting
the frequencies of one track only when another (the key) plays.

## Signal flow

Input → eight bands (type, frequency, gain, Q, slope, channel); a dynamic band's gain moves by
up to its range when its detector (the band's own signal or the key track) passes the threshold,
with attack, release and knee → `outputDb` → output. `dynamics` switches all band dynamics on or
off; `lookahead` adds a 3 ms delay so fast peaks are caught.

## Parameters that matter

- One band: `set_device_params` with `part: "band"`, `partIndex` 1..8 — `band[n].on`,
  `band[n].type`, `band[n].freqHz`, `band[n].gainDb` (static gain), `band[n].q`, and for dynamics
  `band[n].mode` (static or a dynamic mode), `band[n].thresholdDb` (−60..+6 dBFS),
  `band[n].rangeDb` (±30; negative cuts when loud), `band[n].attackMs`, `band[n].releaseMs`,
  `band[n].kneeDb`, `band[n].autoThresh`, `band[n].key` (the band's own signal or the key track),
  `band[n].slope`, `band[n].channel`.
- Globals: `dynamics`, `soloBand`, `outputDb` (±18), `phaseMode`, `lookahead`, analyzer settings.

## Recipes

- **De-esser**: a Bell at 6–8 kHz, `q` 3–4, dynamic, `rangeDb` −6…−9, `attackMs` 1–3,
  `releaseMs` 50–80, threshold so it acts only on S sounds.
- **Tame boomy notes**: a Bell at the boom (100–250 Hz), dynamic, `rangeDb` −4…−6, slower attack 10–20 ms.
- **Vocal pocket in the guitars**: on the guitar bus, a Bell at 2–4 kHz keyed by the vocal track,
  `rangeDb` −3…−5, so the guitars dip only while the vocal sings.

## Common mistakes

- Static gain set where a dynamic range was meant: the cut is always on.
- Threshold set without audio running: watch the band detector levels in `bands` while it plays.
- A key band without a routed key track: check `keyLive`.

## What to check

- `get_device_state`: `bands` (each band's settings, its detector level and, for a dynamic band,
  the gain it has now of its range), `keyTrackId` and `keyLive`, peaks, `latencySamples`,
  `spectrum`.
- Text ids: 0 = a one-line summary, 1 = the live reading, 2 = a guide to the parameter layout and
  units. No numbered commands.
