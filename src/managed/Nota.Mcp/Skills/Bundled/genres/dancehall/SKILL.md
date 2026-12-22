---
name: dancehall
description: How to write dancehall in Nota with built-in devices - 90-110 BPM Jamaican riddims, syncopated digital drums, deep basslines, sparse synth stabs and deejay vocals over a repeating riddim.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [dancehall, jamaican, reggae, riddim, caribbean]
targets:
  genre: dancehall
---

# Dancehall

Jamaican dance music from the 1980s on: a **riddim** (the instrumental) built on syncopated
digital drums, a deep bassline and sparse synth stabs, over which deejays chant and sing.
Many artists voice the same riddim. Modern dancehall overlaps with afrobeats and reggaeton.

## Tempo and feel

- **Tempo:** 90–110 BPM; older digital dancehall 85–95.
- **Swing:** straight, syncopated.
- **Feel:** bouncy, energetic, rhythmic.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | Riddim with deejay intro |
| Verse | 16 | Deejay chant |
| Hook | 8 | Sung or chanted |
| Verse / hook | 24 | |
| Outro | 4–8 | |

## Drums

The "one drop" is reggae; dancehall leans on syncopated kicks and the 3+3+2 pattern:

```
Kick   x . . x . . x . x . . x . . x .     3+3+2 accents
Snare  . . . . x . . . . . . . x . . .
Hat    x . x . x . x . x . x . x . x .
Perc   . . . x . . . . . . . x . . . .     rimshots, digital percussion
```

- In Nota, use **Nota Drum Rack** or **Nota Rhythm** with the *Yard* (dub and reggae) kit.

## Bass and harmony

- **Keys:** minor.
- **Chords:** one or two chords; stabs.
- **Bass:** deep, round, syncopated; the riddim's identity.
- **Melody:** deejay chants, catchy sung hooks.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack or Nota Rhythm, kit *Yard* | |
| Bass | Nota Volt (sine or triangle) | Mono |
| Stabs | Nota Volt or Nota Operator | short digital stabs |
| Vocal | `nota-auto-shift` (modern), `nota-compressor` | |
| Echoes | `nota-delay` | 1/8 dotted throws |
| Space | `nota-reverb` | short |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Riddim-based:** a repeating instrumental with vocal variation.

## Mix and loudness targets

- **Bass and kick heavy,** vocal upfront.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −8 to −6 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Busy riddim:** keep it sparse for the vocal.
