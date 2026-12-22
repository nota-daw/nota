---
name: phonk
description: How to make phonk in Nota with built-in devices - 130-160 BPM drift phonk cowbell melodies, distorted 808s, Memphis rap vocal samples, lo-fi tape texture and heavy saturation, or slower Memphis phonk.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [phonk, drift-phonk, memphis, hip-hop, cowbell]
targets:
  genre: phonk
---

# Phonk

Internet-born music rooted in 1990s Memphis rap: lo-fi, distorted beats with chopped
Memphis vocal samples. Classic phonk is slow and murky (70–90 BPM); drift phonk is fast,
aggressive and built around a cowbell melody and heavily distorted 808s.

## Tempo and feel

- **Tempo:** drift phonk 130–160 BPM; Memphis-style phonk 70–90.
- **Swing:** straight.
- **Feel:** dark, aggressive, hypnotic.

## Form

Short, loop-based: 1:30–2:30.

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | Vocal sample, filtered cowbell |
| Drop | 16 | Cowbell melody, 808, drums |
| Break | 4–8 | Vocal sample, no drums |
| Drop 2 | 16 | |

## Drums

```
Kick   x . . . . . x . x . . . . . . .
Snare  . . . . x . . . . . . . x . . .     clap or snare on 2 and 4 (drift)
Hat    x x x x x x x x x x x x x x x x     1/16 hats, Memphis-style open hats
Cowbel x . . x . . x . . . x . . x . .     the cowbell melody, pitched
```

- In Nota, use **Nota Drum Rack** with the *Neon* or *Crate* kit; a pitched cowbell sample
  played across a scale.

## Bass and harmony

- **Keys:** minor, Phrygian.
- **Melody:** the cowbell plays the melody (pitched sample), with a 2–4 bar phrase.
- **808:** heavily distorted, long.
- **Vocals:** chopped Memphis rap phrases, pitched down, repeated.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Neon* or *Crate* | |
| Cowbell melody | `nota-sampler` with a cowbell one-shot | `nota-sampler.pitchKeytrackPercent` 100, played as a melody |
| 808 | `nota-sampler` with an 808 | long |
| Distortion | `nota-forge` on the 808 and the bus | `nota-forge.stage[1].type` Fuzz, `nota-forge.amountDb` 20 |
| Vocal chops | `nota-sampler` | `nota-sampler.transposeSt` −3…−7 |
| Lo-fi tape | `nota-vintage` | `nota-vintage.Wow`, `nota-vintage.Noise` |
| Grit | `nota-crush` | low bits on samples |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Loop-driven:** cowbell, 808, drums, vocal chop.

## Mix and loudness targets

- **Saturated and loud;** the cowbell cuts through.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −6 to −4 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Clean sound:** phonk is distorted and lo-fi.
- **Unpitched cowbell:** it carries the melody.
