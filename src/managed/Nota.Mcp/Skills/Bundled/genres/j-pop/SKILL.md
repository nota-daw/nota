---
name: j-pop
description: How to write J-pop in Nota with built-in devices - 100-180 BPM dense, bright arrangements, fast chord and key changes, the royal road progression and soaring melodic choruses.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [j-pop, japanese, pop, anime, idol]
targets:
  genre: j-pop
---

# J-Pop

Japanese pop: bright, dense arrangements with many instruments, fast harmonic rhythm and
frequent key changes, busy bass and drums, and soaring, melodic choruses. It covers idol pop,
band-driven pop-rock and anime theme songs (anison).

## Tempo and feel

- **Tempo:** 100–180 BPM; anime openings 150–190.
- **Swing:** straight.
- **Feel:** energetic, emotional, bright.

## Form

The A-melo / B-melo / sabi form, ~4–5 minutes (anime TV size: 89 seconds).

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | Instrumental hook |
| A-melo (verse) | 8–16 | |
| B-melo (pre-chorus) | 8 | Tension, often different chords |
| Sabi (chorus) | 8–16 | The highest, catchiest part |
| Interlude | 4–8 | |
| A / B / Sabi | 32 | |
| C-melo (bridge) | 8 | |
| Last sabi | 16 | Often up a half or whole step |
| Outro | 4–8 | |

## Drums

```
Kick   x . . . . . x . x . . . . . x .
Snare  . . . . x . . . . . . . x . . .
Hat    x x x x x x x x x x x x x x x x     driving 1/16 or 1/8
Crash  x . . . . . . . . . . . . . . .     on section starts
```

- Busy fills; a band kit or a polished pop kit.
- In Nota, use **Nota Drum Rack** with the *Atelier* or *Neon* kit.

## Bass and harmony

- **Keys:** major with frequent modulation.
- **Chords:** the "royal road" progression IVmaj7 – V7 – iii7 – vi (Fmaj7 – G7 – Em7 – Am),
  vi – IV – V – I, secondary dominants, diminished passing chords; 2 chords per bar.
- **Bass:** busy, melodic, often slap or 1/8 driving.
- **Melody:** wide range, singable, with a strong climax in the sabi.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Atelier* or *Neon* | |
| Guitars | recorded through `nota-valve` | Clean (0) and Lead (4) |
| Piano | `nota-mosaic` with a piano | |
| Synths | Nota Volt, Nota Aurora | bright leads and pads |
| Strings and brass | `nota-mosaic` | |
| Bass | recorded or `nota-sampler` | |
| Vocal | `nota-auto-shift`, `nota-compressor` | |
| Space | `nota-reverb` | |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Dense:** many layers, each with its own register.
- **Last chorus key change.**

## Mix and loudness targets

- **Bright and forward;** vocal clear.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −8 to −6 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Slow harmonic rhythm:** J-pop changes chords often.
