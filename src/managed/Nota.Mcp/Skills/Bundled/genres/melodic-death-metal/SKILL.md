---
name: melodic-death-metal
description: How to write melodic death metal in Nota with built-in devices - 140-200 BPM harmonised lead melodies over death metal drums, minor-key riffs, harsh vocals, keyboards and a clear, punchy mix.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [melodic-death-metal, melodeath, metal, gothenburg, extreme]
targets:
  genre: melodic-death-metal
---

# Melodic Death Metal

Death metal with melody first: harmonised twin-guitar leads (the Gothenburg sound) over
fast double-kick and skank beats, minor-key riffs, harsh screamed vocals, sometimes keyboards
and clean choruses. Heavier than heavy metal, more melodic than death metal.

## Tempo and feel

- **Tempo:** 140–200 BPM.
- **Swing:** straight.
- **Feel:** aggressive yet melancholic.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 8 | The lead melody |
| Verse | 16 | Riffs, harsh vocals |
| Chorus | 8 | The lead melody over open chords, maybe clean vocals |
| Verse / chorus | 24 | |
| Bridge / breakdown | 8 | |
| Solo | 16 | Melodic |
| Final chorus | 8–16 | |

## Drums

```
Kick   x x x x x x x x x x x x x x x x     double kick under melodies
Snare  . . . . x . . . . . . . x . . .
Skank  x . x . x . x . x . x . x . x .     skank (kick and snare alternating) in verses
```

- In Nota, use **Nota Drum Rack** with the *Foundry* or *Brass Room* kit.

## Bass and harmony

- **Keys:** minor (E, D, C minor), natural and harmonic minor.
- **Harmony:** i – ♭VI – ♭VII – i, i – iv – ♭VII – ♭III; folk-like melodies.
- **Leads:** twin guitars harmonised in 3rds and 6ths, often doubled by keys.
- **Vocals:** harsh mid-range screams; clean vocals in modern choruses.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Foundry* or *Brass Room* | tight |
| Rhythm guitars | recorded, 4 takes, through `nota-valve` | `nota-valve.Model` Heavy (5), `nota-valve.Gain` 7, `nota-valve.Gate` on |
| Twin leads | two takes harmonised | `nota-valve.Model` Lead (4); `nota-delay` short |
| Keyboards | Nota Aurora or Nota Volt | strings, choirs, lead synths |
| Bass | recorded bass through `nota-forge` | `nota-forge.routing` Multiband |
| Vocal | `nota-compressor` | |
| Space | `nota-reverb` | hall on leads |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Melody-led:** riffs serve the lead melody.
- **Keys:** add atmosphere without masking the guitars.

## Mix and loudness targets

- **Leads clear:** above the rhythm wall.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −8 to −6 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Buried leads:** the melody must be on top.
- **Mud:** tight low end on down-tuned guitars.
