---
name: emo
description: How to write emo in Nota with built-in devices - 100-180 BPM twinkly clean guitar arpeggios, odd tunings, dynamic shifts to distorted choruses, busy drums, confessional and screamed vocals.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [emo, midwest-emo, punk, rock, emotional]
targets:
  genre: emo
---

# Emo

Emotional hardcore and its descendants: confessional lyrics, twinkly clean guitar arpeggios
(Midwest emo), sudden shifts to loud distorted choruses, busy drumming, odd meters and raw
sung-to-screamed vocals. 2000s emo is closer to pop punk; Midwest emo is mathier and cleaner.

## Tempo and feel

- **Tempo:** 100–180 BPM.
- **Meter:** 4/4 with 6/8, 7/8 or 5/4 passages (Midwest emo).
- **Feel:** cathartic, intimate, intense.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 8 | Twinkly guitar alone |
| Verse | 16 | Clean guitars, spoken-sung vocal |
| Chorus | 8 | Distorted, shouted |
| Verse / chorus | 24 | |
| Bridge | 8–16 | Build to a climax, screamed |
| Outro | 8 | Back to clean guitar |

## Drums

```
Kick   x . . x . . x . . . x . . . . .     busy, syncopated
Snare  . . . . x . . . . . . . x . . g
Hat    x . x . x . x . x . x . x . x .     ride in loud sections
```

- Busy, melodic, fill-heavy drumming.
- In Nota, use **Nota Drum Rack** with the *Brass Room* or *Atelier* kit.

## Bass and harmony

- **Keys:** open tunings; major 7, add9 and sus chords.
- **Chords:** Imaj7 – IVmaj7, vi – IV – I – V; open-string drones.
- **Bass:** melodic, sometimes counter-melodic.
- **Melody:** raw, confessional vocals; gang shouts in climaxes.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Brass Room* or *Atelier* | humanised |
| Twinkly guitar | recorded guitar through `nota-valve` | `nota-valve.Model` Clean (0), `nota-valve.Bright` on, `nota-valve.Treble` 7 |
| Distorted guitar | `nota-valve` | `nota-valve.Model` Lead (4), `nota-valve.Gain` 6 |
| Bass | recorded bass through `nota-valve` | `nota-valve.Model` Bass (6) |
| Vocal | `nota-compressor`, `nota-forge` | `nota-forge.stage[1].type` Tube for screams |
| Space | `nota-reverb`, `nota-delay` | room; delay on clean guitars |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Dynamics:** clean–loud contrasts; climactic bridges.
- **Interplay:** two clean guitars with interlocking arpeggios.

## Mix and loudness targets

- **Clean guitars clear and bright;** distorted sections thick.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −10 to −8 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Over-polishing:** emo is raw.
- **No dynamic build:** the catharsis needs a quiet start.
