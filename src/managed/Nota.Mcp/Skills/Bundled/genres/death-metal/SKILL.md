---
name: death-metal
description: How to write death metal in Nota with built-in devices - 100-260 BPM blast beats and double kick, down-tuned tremolo and chromatic riffs, growled vocals, dense high-gain guitars.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [death-metal, metal, extreme, blast-beat, growl]
targets:
  genre: death-metal
---

# Death Metal

Extreme metal at its heaviest: down-tuned, chromatic and tremolo-picked riffs, blast beats and
constant double kick, guttural growled vocals, dark atonal harmony and complex song structures.
Technical death metal adds odd meters and virtuosity; old-school death metal is rawer.

## Tempo and feel

- **Tempo:** 100–260 BPM; blast beats 200+, slower groove sections 100–140.
- **Swing:** straight.
- **Feel:** brutal, dark, relentless.

## Form

Riff-based, many sections; 3–6 minutes.

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | Riff or atmosphere |
| Riff A | 16 | Blast beat, tremolo riff |
| Riff B | 16 | Groove section, double kick |
| Verse | 16 | Growled vocals |
| Breakdown | 8 | Slow, crushing |
| Solo | 8–16 | Chaotic or melodic |
| Riff A / outro | 16 | |

## Drums

The **blast beat** (1/16 at 200+ BPM, kick and snare together or alternating):

```
Kick   x . x . x . x . x . x . x . x .
Snare  . x . x . x . x . x . x . x . x
Cymbal x . x . x . x . x . x . x . x .
Dbl    x x x x x x x x x x x x x x x x     double kick in groove sections
```

- Triggered, tight, clicky kicks.
- In Nota, use **Nota Drum Rack** with the *Foundry* kit; short kick decays.

## Bass and harmony

- **Tuning:** drop C, B or A; keys of C, B minor.
- **Harmony:** chromatic, tritones, diminished, Phrygian and Locrian; few resolutions.
- **Riffs:** tremolo-picked lines, chromatic chugs, pinch harmonics.
- **Vocals:** low guttural growls, rhythmic.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Foundry* | triggered-style, tight |
| Rhythm guitars | recorded, 4 takes, through `nota-valve` | `nota-valve.Model` Heavy (5), `nota-valve.Gain` 8, `nota-valve.Gate` on, `nota-valve.Oversampling` on |
| Tightening | `nota-eq-8` before the amp | cut lows before distortion, boost 1–2 kHz |
| Bass | recorded bass through `nota-forge` | `nota-forge.routing` Multiband — clean lows, distorted mids |
| Vocal | `nota-compressor`, `nota-forge` | `nota-forge.stage[1].type` Tube, low mix |
| Space | `nota-reverb` | short, dark |

## Plug-in alternatives

Nota's built-ins cover amp and effects. No plug-in skill is required.

## Arrangement

- **Riff contrast:** blasts against groove and breakdown sections.
- **Tight unisons:** kick, bass and guitars together.

## Mix and loudness targets

- **Clarity in density:** tight lows, clear kick click, guitars carved around vocals.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −8 to −6 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Mud:** down-tuned guitars need low cuts.
- **Too much gain:** fast riffs blur.
