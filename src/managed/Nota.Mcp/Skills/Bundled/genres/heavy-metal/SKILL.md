---
name: heavy-metal
description: How to write traditional heavy metal in Nota with built-in devices - 100-180 BPM galloping riffs, twin harmonised lead guitars, high-gain tones, pounding drums, operatic vocals and big solos.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [heavy-metal, metal, nwobhm, guitar, classic-metal]
targets:
  genre: heavy-metal
---

# Heavy Metal

Traditional heavy metal from the 1970s and 1980s (NWOBHM and classic metal): galloping riffs,
twin harmonised lead guitars, high-gain but clear tones, pounding drums, operatic high
vocals and long solos.

## Tempo and feel

- **Tempo:** 100–180 BPM; gallops 140–170.
- **Swing:** straight.
- **Feel:** powerful, epic, defiant.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 8 | Riff or twin-guitar melody |
| Verse | 16 | Gallop riff, vocal |
| Pre-chorus | 8 | |
| Chorus | 8 | Anthemic |
| Verse / chorus | 24–32 | |
| Solo section | 16–32 | Trading solos, twin harmonies |
| Final chorus / outro | 8–16 | |

## Drums

```
Kick   x . . x x . . x x . . x x . . x     the gallop (one 1/8 + two 1/16) doubled by the kick
Snare  . . . . x . . . . . . . x . . .
Ride   x . x . x . x . x . x . x . x .     crash-ride
```

- In Nota, use **Nota Drum Rack** with the *Brass Room* kit, a punchy kick.

## Bass and harmony

- **Keys:** E minor, A minor; Aeolian and Phrygian.
- **Chords:** power chords; i – ♭VI – ♭VII, i – ♭VII – ♭VI – ♭VII.
- **Riffs:** galloping rhythms on palm-muted open strings.
- **Bass:** follows the gallop.
- **Melody:** high, operatic vocals; twin guitars harmonised in 3rds.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Brass Room* | tight |
| Rhythm guitars | recorded, two takes panned, through `nota-valve` | `nota-valve.Model` Lead (4), `nota-valve.Gain` 7, `nota-valve.Middle` 6, `nota-valve.Gate` on |
| Twin leads | two lead takes, harmonised a 3rd apart | `nota-valve.Model` Lead (4); `nota-delay` 1/8 |
| Bass | recorded bass through `nota-valve` | `nota-valve.Model` Bass (6) |
| Vocal | `nota-compressor`, `nota-reverb` | plate, long tail |
| Space | `nota-reverb` | big hall |

## Plug-in alternatives

Nota's built-ins cover amp and effects. No plug-in skill is required.

## Arrangement

- **Twin guitars:** harmonised lead lines are a signature.
- **Solos:** long, melodic, often traded.

## Mix and loudness targets

- **Guitars:** clear mids, less scooped than modern metal.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −10 to −8 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Scooped, modern tones:** classic metal keeps the mids.
- **Sloppy gallops:** tight palm muting is essential.
