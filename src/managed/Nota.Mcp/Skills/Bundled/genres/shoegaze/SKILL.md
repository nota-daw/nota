---
name: shoegaze
description: How to write shoegaze in Nota with built-in devices - 80-130 BPM walls of reverb-drenched, pitch-wobbling distorted guitars, buried dreamy vocals, steady drums and a blurred, loud mix.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [shoegaze, dream-pop, alternative, noise, guitar]
targets:
  genre: shoegaze
---

# Shoegaze

Walls of guitar noise turned into atmosphere: layers of distorted, heavily reverbed and
pitch-bending guitars, soft and buried vocals, steady drums and a blurred mix where the parts
melt together. Dream pop is its gentler, cleaner sibling.

## Tempo and feel

- **Tempo:** 80–130 BPM.
- **Swing:** straight.
- **Feel:** dreamy, overwhelming, melancholic.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 8 | A guitar wash fading in |
| Verse | 16 | Wall of guitars, soft vocal |
| Chorus | 8–16 | Even bigger wall, a guitar melody |
| Verse / chorus | 24–32 | |
| Instrumental | 16 | Noise and feedback swells |
| Outro | 8–16 | Fade into reverb |

## Drums

```
Kick   x . . . . . . . x . x . . . . .
Snare  . . . . x . . . . . . . x . . .
Ride   x . x . x . x . x . x . x . x .     washy ride or open hats
```

- Steady and simple; drums are part of the wash.
- In Nota, use **Nota Drum Rack** with the *Brass Room* kit, a big room reverb.

## Bass and harmony

- **Keys:** major with modal colour; open tunings.
- **Chords:** sustained open chords with drones, major 7 and add9; I – IV with pedal tones.
- **Bass:** simple roots, felt more than heard.
- **Melody:** breathy, soft vocals buried in the mix; guitar melodies with pitch bends
  (whammy-bar wobble).

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Brass Room* | |
| Guitar wall | recorded guitars through `nota-forge`, `nota-valve` and `nota-reverb` | `nota-forge.stage[1].type` Fuzz; `nota-valve.Model` Heavy (5); `nota-reverb.Decay` long, `nota-reverb.Dry/Wet` 50 % |
| Reverse reverb wash | `nota-chamber` | `nota-chamber.Shimmer Amount` low, `nota-chamber.Algo Decay` long |
| Pitch wobble | `nota-vintage` | `nota-vintage.Wow` medium to high |
| Movement | `nota-chorus`, `nota-flanger` | |
| Synth pads | Nota Aurora | slow attack |
| Vocal | `nota-reverb`, `nota-delay` | heavy, buried |
| Bass | recorded bass | `nota-valve.Model` Bass (6) |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Layers:** 3–6 guitar layers blur into one texture.
- **Vocals:** another texture, not the focus.

## Mix and loudness targets

- **Blurred:** guitars loud, vocals low, everything reverbed.
- **Low end:** keep the bass clear under the wash.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −10 to −8 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Dry guitars:** shoegaze needs the wash.
- **Vocals on top:** they belong inside the mix.
- **Mud:** high-pass reverbs at 200 Hz.
