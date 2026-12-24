---
name: bachata
description: How to write bachata in Nota with built-in devices - 120-140 BPM Dominican guitar-led songs, chorused requinto arpeggios, bongo and güira rhythms, syncopated bass and romantic vocals.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [bachata, latin, dominican, guitar, romantic]
targets:
  genre: bachata
---

# Bachata

Romantic guitar music from the Dominican Republic: a lead guitar (requinto) playing
arpeggiated, melodic lines, a rhythm guitar, bongos and güira, a syncopated electric bass and
heartfelt vocals. Modern bachata adds pop and R&B production.

## Tempo and feel

- **Tempo:** 120–140 BPM.
- **Swing:** straight 1/8 with the bongo and güira giving the lilt.
- **Feel:** romantic, longing, danceable.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 8 | Requinto melody |
| Verse | 16 | Derecho (basic) rhythm |
| Chorus | 8 | |
| Mambo | 8–16 | Faster, the güira and bongo bell intensify, guitar riffs |
| Verse / chorus | 24 | |
| Outro | 8 | Requinto |

## Drums

```
Bongo  x . x x x . x x x . x x x . x x     bongo pattern, accent on 4
Guira  x . x x x . x x x . x x x . x x     the güira scrape (long-short-short)
Bass   x . . . . . x . x . . . . . x .     syncopated, accent before 1
Kick   x . . . x . . . x . . . x . . .     modern bachata only
```

- In Nota, use **Nota Drum Rack** with the *Terra* kit.

## Bass and harmony

- **Keys:** minor (A, E, B minor) and major.
- **Chords:** i – iv – V7, I – vi – IV – V; simple.
- **Bass:** syncopated, anticipating beat 1.
- **Melody:** emotional vocals; requinto arpeggios in 3rds and runs.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Percussion | Nota Drum Rack, kit *Terra* | |
| Requinto | recorded, or `nota-mosaic`, through `nota-chorus` | `nota-chorus.mode` Classic, `nota-chorus.mixPercent` 30 — the bright chorused bachata tone |
| Rhythm guitar | recorded or `nota-mosaic` | |
| Bass | `nota-sampler` with an electric bass | |
| Vocal | `nota-compressor`, `nota-reverb` | |
| Space | `nota-reverb` | plate |

## Plug-in alternatives

Nota's built-ins cover the effects; guitars are recorded or sampled. No plug-in skill is
required.

## Arrangement

- **Guitar-led;** the mambo section lifts the energy.

## Mix and loudness targets

- **Bright chorused guitars,** clear vocal, warm bass.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −10 to −8 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Dull guitars:** the bright, chorused requinto is essential.
