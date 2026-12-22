---
name: nota-keys
description: How to voice Nota Keys — tine, suitcase, reed and clav electric pianos — with hardness, pickup, bark, tremolo, phaser and cabinet.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [instrument, electric-piano, keys, rhodes, clav]
targets:
  device: { family: instrument, kind: 16, version: 1 }
---

# Nota Keys

## What it is for

A modelled electric piano: Tine, Suitcase, Reed or Clav. Soul and neo-soul chords, lo-fi keys,
funk clav, ballads and pads with tremolo.

## Signal flow

Hammer (`hardnessPercent`, `velocityHardnessPercent`) strikes a tine / reed / string (`model`,
`decayPercent`, `brightPercent`, `bodyPercent`, `tuneCents`, `agePercent`) → pickup transfer
curve (`symmetryPercent` — off-centre adds the bark — `distancePercent`, `pickup`) → `damperPercent`
and `pedal` → preamp (`drivePercent`) → `tremolo` (`tremoloRate`, `tremoloDepthPercent`) → `phaser`
(`phaserRateHz`) → chorus (`chorusMixPercent`) → `cabinet` → `volumeDb`. `voices` sets the limit.

## Parameters that matter

`set_device_params` values in musical terms. `model` also resets the pickup and cabinet voiced
for it unless you pass them. A value it cannot use fails the whole call and nothing changes.

## Recipes

- **Classic soul Rhodes**: `model` "Tine", `hardnessPercent` 40, `symmetryPercent` 20 (a little
  bark), `tremolo` "stereo", `tremoloRate` "1/8", `tremoloDepthPercent` 40.
- **Lo-fi keys**: `agePercent` 60, `brightPercent` 35, `drivePercent` 20, a chorus touch.
- **Funky clav**: `model` "Clav", `pickup` "Upper", `damperPercent` 70, `phaser` true.
- **Wurly growl**: `model` "Reed", `distancePercent` 20, `drivePercent` 40.

## Common mistakes

- Too much `drivePercent` with a hard hammer: harsh on loud notes.
- Sustain pedal down from an earlier edit (`pedalDown`): notes ring into each other.

## What to check

- `get_device_state`: `summary`, `guide`, `model`, `activeVoices` / `voiceLimit`, `heldNotes`,
  `pedalHeld`, `pedalDown`, `lastNote`, `outputPeakDb`, `barkDb` (2nd harmonic against the
  fundamental) and `harmonicsDb` (H1..H8 of the pickup curve at full velocity).
