---
name: metalcore
description: How to write metalcore in Nota with built-in devices - 120-200 BPM chugging riffs and breakdowns, melodic death metal leads, screamed verses and clean sung choruses, tight edited drums and a loud mix.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [metalcore, metal, hardcore, breakdown, modern-metal]
targets:
  genre: metalcore
---

# Metalcore

Metal crossed with hardcore punk: chugging riffs, mosh breakdowns, melodic death metal leads,
screamed verses and clean sung choruses, heavily edited drums and an extremely tight, loud
modern production. Modern metalcore adds synths and electronic elements.

## Tempo and feel

- **Tempo:** 120–200 BPM; breakdowns in half-time.
- **Swing:** straight.
- **Feel:** aggressive, anthemic, precise.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | Riff or synth |
| Verse | 16 | Screamed, chugging riff |
| Pre-chorus | 4–8 | Build |
| Chorus | 8 | Clean sung, open chords |
| Verse / chorus | 24 | |
| Breakdown | 8–16 | Half-time chugs, syncopated with kick |
| Final chorus | 8–16 | |

## Drums

```
Kick   x . . x . . x . . . x . . x . .     breakdown: kick doubles the chug rhythm
Snare  . . . . . . . . x . . . . . . .     half-time snare on 3
China  x . . . x . . . x . . . x . . .     china cymbal accents
```

- Sample-replaced, perfectly edited drums.
- In Nota, use **Nota Drum Rack** with the *Foundry* or *Brass Room* kit.

## Bass and harmony

- **Tuning:** drop C to drop A; minor.
- **Chords:** open chords in choruses (i – ♭VI – ♭III – ♭VII); chugs on the open string.
- **Breakdowns:** syncopated chugs with gaps; kick in unison.
- **Vocals:** screamed verses, clean melodic choruses.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Foundry* or *Brass Room* | quantised, tight |
| Rhythm guitars | recorded, 4 takes, through `nota-valve` | `nota-valve.Model` Heavy (5), `nota-valve.Gain` 7, `nota-valve.Gate` on |
| Tightening | `nota-eq-8` before the amp | cut lows before distortion |
| Leads | `nota-valve` Lead (4) | `nota-delay` 1/8 |
| Synths | Nota Volt or Nota Aurora | pads and arps |
| Bass | recorded bass through `nota-forge` | `nota-forge.routing` Multiband |
| Breakdown drops | Nota Volt (sine with pitch envelope) | sub drops on the first hit |
| Vocal | `nota-compressor`, `nota-dynamic-eq` | |
| Space | `nota-reverb` | |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Scream–clean contrast:** verses heavy, choruses melodic.
- **Breakdowns:** the climax; a sub drop on the first hit.

## Mix and loudness targets

- **Tight and loud:** gated, edited, compressed.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −7 to −5 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Loose timing:** metalcore is surgically tight.
- **Weak clean chorus:** it is the song's hook.
