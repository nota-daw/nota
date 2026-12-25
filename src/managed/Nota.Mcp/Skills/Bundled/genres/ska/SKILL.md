---
name: ska
description: How to write ska in Nota with built-in devices - 110-180 BPM off-beat guitar and piano upstrokes, walking bass, unison horn riffs and driving drums, from Jamaican ska to 2-tone and ska punk.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [ska, 2-tone, ska-punk, jamaican, horns]
targets:
  genre: ska
---

# Ska

Jamaican music from the early 1960s and its revivals: guitar and piano upstrokes on every
off-beat, a walking bass, a horn section playing unison riffs, and a driving beat. 2-tone
(UK, late 1970s) adds punk energy; ska punk is fast and distorted.

## Tempo and feel

- **Tempo:** 110–140 BPM (traditional), 140–180 (2-tone and ska punk).
- **Swing:** a light shuffle in traditional ska; straight in ska punk.
- **Feel:** upbeat, bouncy, joyful.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | Horn riff |
| Verse | 16 | Skank, bass, vocal |
| Chorus | 8 | Horns join |
| Horn solo | 8–16 | |
| Verse / chorus | 24 | |
| Outro | 4–8 | Horn riff |

## Drums

```
Kick   x . . . x . . . x . . . x . . .
Snare  . . . . x . . . . . . . x . . .     rim shots on 2 and 4
Hat    . . x . . . x . . . x . . . x .     open hats on the off-beats
Skank  . . x . . . x . . . x . . . x .     guitar and piano upstrokes on every off-beat
```

- In Nota, use **Nota Drum Rack** with the *Atelier* or *Yard* kit.

## Bass and harmony

- **Keys:** major (B♭, F, C) and minor.
- **Chords:** I – IV – V, I – vi – IV – V.
- **Bass:** walking quarter notes.
- **Melody:** horn riffs in unison or harmony; energetic vocals.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Atelier* or *Yard* | |
| Skank guitar | recorded through `nota-valve` | `nota-valve.Model` Clean (0), bright, short |
| Ska punk guitar | `nota-valve` | `nota-valve.Model` Lead (4) |
| Piano and organ | `nota-mosaic`, Nota Volt | off-beat chops |
| Horns | `nota-mosaic` with trumpet, trombone, sax | |
| Bass | `nota-sampler` with an electric bass | |
| Space | `nota-reverb` | room |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Off-beat skank** never stops; horns carry the hooks.

## Mix and loudness targets

- **Horns bright,** skank crisp, bass warm.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −10 to −8 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Skank on the beat:** it must be on the off-beat.
