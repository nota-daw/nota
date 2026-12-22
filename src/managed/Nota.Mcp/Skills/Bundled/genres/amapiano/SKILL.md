---
name: amapiano
description: How to write amapiano in Nota with built-in devices - 110-115 BPM South African house with gliding log-drum basslines, shakers, jazzy piano chords, soft pads and airy vocals.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [amapiano, south-african, house, log-drum, african]
targets:
  genre: amapiano
---

# Amapiano

South African house music from the mid-2010s: a slow, deep groove at 110–115 BPM with the
signature **log drum** (a pitched, gliding percussive bass), shakers and swung percussion,
jazzy and soulful piano chords, soft pads, airy vocals and long tracks that build slowly.

## Tempo and feel

- **Tempo:** 110–115 BPM; 112–113 typical.
- **Swing:** 54–58 % on shakers and percussion.
- **Feel:** relaxed, deep, hypnotic.

## Form

Long, DJ-friendly: 5–8 minutes.

| Section | Bars | What happens |
|---|---|---|
| Intro | 16–32 | Shakers, percussion, chords |
| Groove | 32 | Log drum enters, vocals |
| Break | 16 | Log drum out, piano and pads |
| Groove 2 | 32 | Log drum variations |
| Outro | 16–32 | |

## Drums

```
Kick   x . . . x . . . x . . . x . . .     soft kick, sometimes only on 1 and 3
Clap   . . . . x . . . . . . . x . . .     or a rim
Shaker x x x x x x x x x x x x x x x x     swung, accented
Log    x . . x . . x . . . x . . x . .     log drum bass pattern, pitched and gliding
Perc   . . x . . . . x . . x . . . . x     congas, wood blocks
```

- In Nota, use **Nota Drum Rack** with the *Lagoon* (amapiano log drums) kit; Swing 56 %.

## Bass and harmony

- **Keys:** minor and Dorian; jazzy.
- **Chords:** minor 9, major 7 and dominant 9 on piano; ii – V – i loops.
- **Log drum:** the bass — short, punchy, pitched notes with glides, syncopated.
- **Melody:** airy, repeated vocal phrases; piano licks.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums and log drum | Nota Drum Rack, kit *Lagoon* | Swing 56 % |
| Log drum as an instrument | `nota-sampler` with the log-drum one-shot | `nota-sampler.voices` mono, `nota-sampler.glideMs` 40–80, `nota-sampler.pitchKeytrackPercent` 100 |
| Log drum drive | `nota-forge` | `nota-forge.stage[1].type` Tube, light |
| Piano | `nota-mosaic` with a piano, or `nota-keys` | jazzy voicings |
| Pads | Nota Aurora | soft |
| Vocal | `nota-reverb`, `nota-delay` | airy |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Slow build:** layers enter over long sections.
- **Log drum variations** keep the groove moving.

## Mix and loudness targets

- **Log drum loud** and mono; percussion wide.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −9 to −7 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Too fast:** amapiano is slower than house.
- **Unpitched log drum:** it must play the bassline.
