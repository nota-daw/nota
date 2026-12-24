---
name: grunge
description: How to write grunge in Nota with built-in devices - 90-140 BPM sludgy distorted guitars, quiet-loud dynamics, drop-D riffs, heavy bass, pounding drums and raw, angsty vocals with a dark mix.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [grunge, rock, alternative, 90s, seattle]
targets:
  genre: grunge
---

# Grunge

Seattle rock of the late 1980s and 1990s: sludgy, distorted guitars, quiet-loud dynamics,
drop-D riffs mixing punk and heavy metal, a heavy bass, pounding drums and raw, angsty vocals.
The sound is dark, thick and unpolished.

## Tempo and feel

- **Tempo:** 90–140 BPM; sludge sections slower.
- **Swing:** straight; heavy, behind-the-beat feel.
- **Feel:** angry, apathetic, heavy.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | Clean riff or heavy riff |
| Verse | 8–16 | Quiet: clean guitar, bass, drums |
| Chorus | 8 | Loud: distorted guitars |
| Verse / chorus | 16–24 | |
| Solo | 8 | Noisy, melodic |
| Final chorus | 8–16 | |

## Drums

```
Kick   x . . . . . . . x . x . . . . .
Snare  . . . . x . . . . . . . x . . .     hit hard
Hat    x . x . x . x . x . x . x . x .     washy open hats in choruses
Crash  x . . . . . . . x . . . . . . .
```

- Big, hard-hit drums in a room.
- In Nota, use **Nota Drum Rack** with the *Brass Room* kit.

## Bass and harmony

- **Keys:** drop D, E; minor.
- **Chords:** power chords with chromatic moves, ♭VI and ♭III; D5 – F5 – G5.
- **Bass:** heavy, distorted in choruses.
- **Melody:** low, mumbled verses and screamed or belted choruses.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Brass Room* | humanised |
| Clean verse guitar | recorded guitar through `nota-valve` and `nota-chorus` | `nota-valve.Model` Clean (0) |
| Distorted guitar | `nota-forge` and `nota-valve` | `nota-forge.stage[1].type` Fuzz; `nota-valve.Model` Heavy (5), `nota-valve.Middle` 5 |
| Bass | recorded bass through `nota-valve` | `nota-valve.Model` Bass (6), `nota-valve.Gain` 6 in choruses |
| Vocal | `nota-forge` light, `nota-compressor` | double-tracked choruses |
| Space | `nota-reverb` | room |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Quiet-loud:** sudden switches between clean verses and loud choruses.
- **Layers:** thick doubled guitars in choruses.

## Mix and loudness targets

- **Dark and thick:** mid-heavy guitars, little top-end sparkle.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −10 to −8 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Polished tones:** grunge is raw and sludgy.
- **No dynamics:** the quiet-loud switch is essential.
