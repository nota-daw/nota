---
name: grime
description: How to make grime beats in Nota with built-in devices - 140 BPM sparse, jagged drums, square-wave and Eski-style synths, sub-bass stabs, eight-bar MC sections and a raw, cold East London sound.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [grime, uk, rap, electronic, 140]
targets:
  genre: grime
---

# Grime

East London MC music from the early 2000s: sparse, jagged beats at 140 BPM, cold
square-wave synth riffs (the "Eski" sound), sub-bass stabs, string stabs and video-game
sounds, built for MCs spitting 8- and 16-bar sections.

## Tempo and feel

- **Tempo:** 140 BPM (double-time flows over a half-time feel).
- **Swing:** straight; jagged syncopation.
- **Feel:** raw, aggressive, minimal.

## Form

Built for MCs: 8- and 16-bar blocks.

| Section | Bars | What happens |
|---|---|---|
| Intro | 8 | Riff alone |
| Verse | 16 | Full beat |
| Hook | 8 | |
| Verse / hook | 24–32 | |
| Outro | 8 | |

## Drums

```
Kick   x . . . . . . . . . x . . . . .
Snare  . . . . . . . . x . . . . . . .     half-time snare or clap
Hat    . . x . . x . . . . x . . x . .     sparse, syncopated
Perc   x . . x . . . . . x . . . . . .     gunshot, glass, metallic hits
```

- In Nota, use **Nota Rhythm** or **Nota Drum Rack** with the *Circuit* or *Byte* kit.

## Bass and harmony

- **Keys:** minor, often atonal.
- **Harmony:** stabs rather than progressions; square-wave riffs.
- **Bass:** sub-bass stabs (sine) or a distorted square bass.
- **Melody:** cold, repetitive synth riffs; string stabs; MCs carry the rest.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Rhythm or Nota Drum Rack, kit *Circuit* or *Byte* | |
| Square lead | Nota Volt (square, no filter) | short, staccato |
| Sub stabs | Nota Volt (sine) | short decay |
| String stabs | `nota-mosaic` or `nota-sampler` | |
| Grit | `nota-crush` | `nota-crush.Bits` 8–10 |
| Space | `nota-reverb` | dry overall |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Minimal:** 3–5 elements; the MC is the lead.

## Mix and loudness targets

- **Dry, raw,** loud sub.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −8 to −6 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Too lush:** grime is cold and sparse.
