---
name: nota-sampler
description: How to play one sample across the keyboard with Nota Sampler — window, loop, root, envelope, filter and glide.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [instrument, sampler, sample, loop]
targets:
  device: { family: instrument, kind: 1, version: 1 }
---

# Nota Sampler

## What it is for

One sample pitched by the key relative to a root note: one-shots and vocal chops played
melodically, looped pads from a texture, reversed swells, 808-style basses from a single hit.

## Signal flow

Sample (window `startSec`..`endSec`, `loop` Off / Fwd / Ping / Rev with `loopStartSec`,
`loopEndSec`, `crossfadeMs`, `reverse`, `gainDb`) → pitch (`root`, `transposeSt`, `detuneCents`,
`pitchKeytrackPercent`, `glideMs`) → amp envelope (`attackMs`, `decayMs`, `sustainDb`,
`releaseMs`, `velocityPercent`) → filter (`filter` Off / LP / HP / BP, `cutoffHz`,
`resonancePercent`, `filterKeytrackPercent`, `envToCutoff` with `envOctaves`) → `volumeDb`,
`panPercent`, `outputPercent`.

## Parameters that matter

`set_device_params` values, in real units. One-shot tools: `trimSilence` (start and end to where
the sound begins and fades, −48 dB), `snapToZero` (start, end and loop to zero crossings),
`detectRoot` (root from a note in the file name). `voices` sets poly or mono behaviour.

## Recipes

- **Melodic vocal chop**: `detectRoot` true (or set `root`), `trimSilence` true, `releaseMs` 100–200.
- **Pad from a texture**: `loop` "Fwd" over a steady section, `crossfadeMs` 50–100, `attackMs`
  300–800, `releaseMs` 1000+.
- **808 bass from a kick**: `root` at the kick's pitch, mono voices with `glideMs` 40–80, long `decayMs`.
- **Reverse swell**: `reverse` true, `attackMs` long.

## Common mistakes

- The wrong root: everything plays out of tune; check `detectedRoot` or tune by ear against the song.
- Clicks at loop points: `snapToZero` true and a crossfade.

## What to check

- `get_device_state`: `summary`, `guide` (what each 0..1 raw value means, with ids for raw id
  edits), `hasSample`, `sampleName`, `durationSec`, `detectedRoot`, `soundStartSec` /
  `soundEndSec`, `values` (every setting in real units) and `live` (voices, play position,
  envelope stage, the cutoff after modulation).
