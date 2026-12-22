---
name: nota-mosaic
description: How to shape a Nota Mosaic multisample instrument — voices, release samples, velocity, envelope, filter — and inspect its zones.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [instrument, multisample, sampler, sfz, soundfont]
targets:
  device: { family: instrument, kind: 17, version: 1 }
---

# Nota Mosaic

## What it is for

The multisample instrument: SFZ, SF2, a folder of samples, a factory program or a registry pack.
Realistic pianos, strings, guitars and drums with velocity layers, round robins and release
samples.

## Signal flow

Note → zones (by key and velocity, round robin within groups, release zones on note-off) →
shared voice settings (`voiceMode` Poly / Mono / Choke, `polyphony`, `perKey`, `oldFadeMs`,
`glideMs`, `bendSemitones`) → amp envelope (`attackMs`, `decayMs`, `sustainPercent`, `releaseMs`;
`velocityPercent`, `velocityCurve`) → `filter` (`cutoffHz`, `resonancePercent`) →
`transposeSemitones` → `volumeDb`. Release samples: `releaseTriggers`, `releaseVolumeDb`,
`releaseDropDb`. `pedal` listens to CC64.

## Parameters that matter

`set_device_params` values (the shared sound). Per-zone edits have their own tool
(`set_mosaic_zone`); read zones with `get_device_state` options `includeZones` true.

## Recipes

- **Softer piano**: `velocityCurve` −30, `filter` "LP" with `cutoffHz` 6000.
- **Natural releases**: `releaseTriggers` true, `releaseVolumeDb` −6, `releaseDropDb` −12.
- **Mono lead from a multisample**: `voiceMode` "Mono", `glideMs` 60.
- **Hi-hat choke**: `voiceMode` "Choke".

## Common mistakes

- Missing sample files after moving a project (`missingFiles`): reload the program or pack.
- A long `releaseMs` with release samples on: tails and release noise stack up.

## What to check

- `get_device_state`: `summary`, `guide`, `name`, `source`, `pack`, `preset`, `loading`,
  `files` / `missingFiles`, `ramMb`, `zones`, `roots`, `velocityLayers`, `releaseZones`,
  `groups`, `activeVoices` / `voiceLimit`, `perKey`, `pedalDown`, and `zoneList` with
  `includeZones`.
