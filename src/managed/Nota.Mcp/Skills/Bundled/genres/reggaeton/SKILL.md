---
name: reggaeton
description: How to write reggaeton in Nota with built-in devices - 88-100 BPM dembow rhythm, deep 808 and sub bass, minor-key synth and guitar loops, Spanish vocal flows with autotune and a loud, punchy mix.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [reggaeton, latin, dembow, urbano, perreo]
targets:
  genre: reggaeton
---

# Reggaeton

Latin urban music from Puerto Rico and Panama built on the **dembow** rhythm: a steady kick on
every beat with a syncopated snare, deep basses, minor-key loops and sung or rapped Spanish
vocals with autotune. Modern reggaeton blends with pop, trap (Latin trap) and dancehall.

## Tempo and feel

- **Tempo:** 88–100 BPM; 90–96 typical.
- **Swing:** straight; the dembow's syncopation gives the bounce.
- **Feel:** sensual, bouncy, danceable.

## Form

Pop form with a repeated chorus, 3–4 minutes.

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | A melody or vocal tag, often without drums |
| Verse | 16 | Dembow, bass, vocal |
| Pre-chorus | 4–8 | Drums thin, build |
| Chorus | 8–16 | Full beat, the hook |
| Verse 2 / chorus | 24–32 | Featured artist verse |
| Bridge | 8 | Drums out or half-time |
| Final chorus | 8–16 | |

## Drums

The **dembow** over one bar of sixteen 1/16 steps:

```
Kick   x . . . x . . . x . . . x . . .     kick on every beat
Snare  . . . x . . x . . . . x . . x .     the dembow snare: "a" of 1, "and" of 2, repeated
Hat    x . x . x . x . x . x . x . x .     1/8 hats; trap rolls in modern tracks
Perc   . . . . . . . . . . . . . . x .     timbales, rims, shakers
```

- In Nota, use **Nota Drum Rack** or **Nota Rhythm** with the *Neon* kit, or *Yard* for a
  dancehall flavour.

## Bass and harmony

- **Keys:** minor (A, B, C♯, F♯ minor).
- **Chords:** i – VI – III – VII and i – iv – v loops; 2–4 chord, 4-bar loops.
- **Bass:** a deep 808 or sub following the kick and the dembow accents, with slides.
- **Melody:** catchy vocal hooks with autotune; synth plucks, a nylon guitar or a piano riff.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack or Nota Rhythm, kit *Neon* or *Yard* | straight |
| 808 | `nota-sampler` with an 808 | `nota-sampler.voices` mono, `nota-sampler.glideMs` 50 |
| Synth plucks and leads | Nota Volt or Nota Aurora | short, with delay |
| Nylon guitar or piano | `nota-mosaic` with a multisample | |
| Vocal autotune | `nota-auto-shift` | key set, `nota-auto-shift.Speed` fast |
| Vocal chain | `nota-compressor`, `nota-dynamic-eq` | bright and dense |
| Transitions | `nota-auto-filter`, `nota-beat-repeat` | filtered drums into the chorus |
| Space | `nota-reverb` and `nota-delay` | 1/4 and 1/8 dotted delay on vocals |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Density:** drums, bass, 2–3 melodic layers, vocals.
- **Energy curve:** the drop-out before the chorus is key.
- **Hooks:** a vocal tag or the artist's signature phrase in the intro.

## Mix and loudness targets

- **Kick and 808:** punchy and loud; mono below 120 Hz.
- **Vocal:** upfront and bright.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −7 to −5 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Wrong dembow:** the snare pattern must be exact.
- **Muddy low end:** kick and 808 overlapping.
- **Too many melodic layers:** leave room for the vocal.
