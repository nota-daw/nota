---
name: doom-metal
description: How to write doom metal in Nota with built-in devices - 50-80 BPM crushing slow riffs, down-tuned fuzz guitars, huge drums with space, sorrowful melodies, clean or growled vocals and a thick mix.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [doom-metal, metal, stoner, sludge, slow]
targets:
  genre: doom-metal
---

# Doom Metal

Slow, heavy and mournful metal: crushing riffs at very slow tempos, down-tuned fuzzed guitars,
huge drums with long gaps, sorrowful melodies and clean, operatic or growled vocals. Stoner
doom is groovy and fuzzy; funeral doom is glacial and despairing.

## Tempo and feel

- **Tempo:** 50–80 BPM; funeral doom below 50.
- **Swing:** straight or a heavy shuffle (stoner).
- **Feel:** heavy, sad, hypnotic.

## Form

Long, slow pieces; 6–15 minutes.

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | A riff alone, feedback |
| Verse | 16 | Riff, vocals |
| Chorus | 8 | Open chords, melody |
| Riff section | 16–32 | Repeated, building |
| Breakdown | 8–16 | Even slower or quiet |
| Outro | 8–16 | Feedback, decay |

## Drums

```
Kick   x . . . . . . . . . . . . . . .     sparse, heavy
Snare  . . . . . . . . x . . . . . . .     a huge snare on 3 (half-time)
Ride   x . . . x . . . x . . . x . . .     crash-ride wash
```

- Big, roomy, slow drums; long cymbal sustain.
- In Nota, use **Nota Drum Rack** with the *Brass Room* kit, extra room reverb.

## Bass and harmony

- **Tuning:** low (C, B, A); minor, Phrygian, tritones.
- **Harmony:** power chords, ♭II and ♭V movements, slow minor progressions.
- **Riffs:** slow, sustained, with bends and vibrato.
- **Vocals:** mournful clean singing or deep growls.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Brass Room* | heavy room |
| Fuzz guitars | recorded through `nota-forge` and `nota-valve` | `nota-forge.stage[1].type` Fuzz; `nota-valve.Model` Heavy (5), `nota-valve.Bass` 7, `nota-valve.Middle` 6 |
| Bass | recorded bass through `nota-forge` | fuzzy, thick |
| Organ or synth | Nota Volt | drones |
| Vocal | `nota-reverb`, `nota-delay` | long tails |
| Space | `nota-reverb` | big hall |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Space between hits:** silence makes the weight.
- **Repetition:** riffs repeat and build slowly.

## Mix and loudness targets

- **Thick low mids:** guitars and bass huge, but separated.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −10 to −8 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Rushing:** doom needs patience.
- **Mud:** carve bass and guitars apart.
