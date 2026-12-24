---
name: afrobeats
description: How to write Afrobeats in Nota with built-in devices - 95-115 BPM syncopated West African grooves, shakers and log-drum-style percussion, highlife guitar, warm bass and melodic, chant-like vocals.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [afrobeats, afropop, african, dance, amapiano]
targets:
  genre: afrobeats
---

# Afrobeats

Contemporary West African pop from Nigeria and Ghana: syncopated grooves with shakers and
layered percussion, a bouncy kick, highlife-inspired guitar lines, warm basses and melodic,
often chant-like vocals in English, Pidgin, Yoruba and other languages. Amapiano (South
Africa) adds log drums and slower, jazzier grooves.

## Tempo and feel

- **Tempo:** 95–115 BPM; 100–108 typical; amapiano 110–115.
- **Swing:** 54–60 % on 1/16 percussion.
- **Feel:** relaxed but bouncy; made to dance.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | Percussion and a vocal tag |
| Verse | 16 | Groove, bass, vocal |
| Chorus | 8 | The hook, often chanted |
| Verse 2 / chorus | 24 | |
| Bridge | 8 | Percussion breakdown |
| Final chorus / outro | 8–16 | |

## Drums

```
Kick   x . . . . . x . . . x . . . . .     a bouncy, syncopated kick
Snare  . . . . . . . x . . . . . . . x     rim or snare off the backbeat
Shaker x x x x x x x x x x x x x x x x     the 1/16 shaker with accents (the pulse)
Perc   . . x . . x . . . x . . x . . .     congas, talking drum, bells
Log    x . . x . . x . . . x . . x . .     amapiano log drum (a pitched, gliding bass drum)
```

- Percussion carries the groove; the kick is lighter than in pop.
- In Nota, use **Nota Drum Rack** with the *Lagoon* (amapiano log drums) or *Terra* (hand
  percussion) kit, Swing 56 %.

## Bass and harmony

- **Keys:** major and minor; often major-pentatonic melodies.
- **Chords:** simple 2–4 chord loops: I – vi – IV – V, ii – V – I; amapiano uses jazzy 7ths
  and 9ths.
- **Bass:** warm, melodic and syncopated; in amapiano the log drum is the bass.
- **Guitar:** highlife-style clean, picked melodic lines that loop.
- **Melody:** repetitive, chant-like hooks; call and response; melodic flows.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Percussion | Nota Drum Rack, kit *Lagoon* or *Terra* | Swing 56 %, humanised |
| Log drum | `nota-sampler` with a log drum, or Nota Volt (sine with pitch envelope) | `nota-sampler.glideMs` 40 |
| Highlife guitar | recorded guitar through `nota-valve` | `nota-valve.Model` Clean (0), bright |
| Keys | `nota-keys` or `nota-mosaic` with a piano | |
| Marimba and kalimba | `nota-physical` | bar resonators, short |
| Bass | Nota Volt (sine) or `nota-sampler` | warm |
| Vocal | `nota-auto-shift` (light), `nota-compressor` | |
| Space | `nota-reverb` and `nota-delay` | plate on vocals; 1/8 delays on guitars |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Density:** 4–6 percussion layers, bass, guitar or keys, vocal.
- **Energy curve:** steady; the groove repeats with small changes.
- **Percussion breaks:** strip to shakers and congas before the chorus.

## Mix and loudness targets

- **Percussion:** clear, wide, bright.
- **Low end:** warm, mono below 120 Hz.
- **Vocal:** upfront, warm.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −9 to −7 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Four-on-the-floor kick:** that turns it into house.
- **Straight percussion:** the groove needs swing and accents.
- **Overcomplicated harmony:** Afrobeats is groove-first.
