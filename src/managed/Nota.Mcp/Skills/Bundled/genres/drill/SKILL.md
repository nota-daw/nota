---
name: drill
description: How to make UK and Brooklyn drill beats in Nota with built-in devices - 140-145 BPM half-time with sliding 808s, syncopated snares, triplet hi-hats, dark minor melodies, strings and choirs.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [drill, uk-drill, hip-hop, trap, 808]
targets:
  genre: drill
---

# Drill

Dark, menacing rap music born in Chicago and reshaped in London (UK drill) and Brooklyn:
half-time beats at 140 BPM with syncopated, off-beat snares, triplet and sliding hi-hats,
gliding 808 basslines that change pitch constantly, and dark minor melodies on strings,
pianos, choirs and bells.

## Tempo and feel

- **Tempo:** 140–145 BPM (felt at 70).
- **Swing:** straight 1/16 with triplet hats.
- **Feel:** dark, tense, aggressive.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | Melody, a producer tag |
| Hook | 8–16 | Full beat |
| Verse | 16 | Variations in hats and 808 |
| Hook | 8–16 | |
| Verse 2 / outro | 16 | |

## Drums

The UK drill snare sits late (beat 3 plus a syncopated hit):

```
Kick   x . . . . . . . . . x . . . . .     sparse, often only the 808
Snare  . . . . . . . . x . . . . . . x     snare on 3 and on the last 1/16 (the drill bounce)
Hat    x . . x . . x . x . . x . . x .     triplet-feel hat patterns (3+3+2 groupings)
Perc   . . . . . . . x . . . . . . . .     rims and percs
```

- Hats in 3-3-2 groupings and triplet rolls; snares sometimes on 2-and-a-bit.
- In Nota, use **Nota Drum Rack** with the *Neon* kit.

## Bass and harmony

- **Keys:** minor, harmonic minor, Phrygian (C♯, F, G minor).
- **Harmony:** dark minor loops, diminished and Phrygian moves.
- **808:** the signature — sliding constantly between notes (glide 80–150 ms), rhythmic and
  melodic.
- **Melody:** strings, pianos, choirs, bells and flutes; sinister and repetitive.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Neon* | |
| Sliding 808 | `nota-sampler` with an 808 | `nota-sampler.voices` mono, `nota-sampler.glideMs` 100–150; overlapping notes to slide |
| 808 grit | `nota-forge` | `nota-forge.routing` Multiband |
| Strings and choirs | `nota-mosaic` with multisamples, or Nota Aurora | |
| Piano and bells | `nota-mosaic`, `nota-physical` | |
| Melody key | `nota-scale` | `nota-scale.scale` harmonic minor |
| Space | `nota-reverb` | dark hall on melodies |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Variation:** change hats and 808 slides every 4 bars.
- **Melody:** one dark loop, few layers.

## Mix and loudness targets

- **808 forward,** mono, with audible harmonics.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −8 to −6 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Trap snare on 3 only:** drill needs its syncopated snare.
- **Static 808:** it must slide.
