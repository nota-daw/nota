---
name: jersey-club
description: How to make Jersey club in Nota with built-in devices - 130-145 BPM bouncy triplet-feel kick patterns, bed-squeak and vocal chop samples, chopped R&B hooks and a high-energy, sample-driven groove.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [jersey-club, club, dance, hip-hop, vocal-chops]
targets:
  genre: jersey-club
---

# Jersey Club

High-energy club music from Newark: bouncy kick patterns in a triplet-like rhythm (the
"five-kick" pattern), bed-squeak and gunshot samples, chopped and repeated vocal phrases,
often remixing R&B or pop hooks. Close to Baltimore club, faster and bouncier.

## Tempo and feel

- **Tempo:** 130–145 BPM; 140 typical.
- **Swing:** straight, with the kick's syncopation giving the bounce.
- **Feel:** bouncy, playful, frantic.

## Form

Short: 2–3 minutes.

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | Vocal chop |
| Drop | 16 | Kick pattern, chops |
| Break | 8 | The R&B hook |
| Drop 2 | 16 | |

## Drums

The Jersey kick (sixteen 1/16 steps):

```
Kick   x . . x . . x . x . x . x . . .     the bouncy kick pattern (variations abound)
Clap   . . . . x . . . . . . . x . . .
Squeak . . x . . . . . . . x . . . . .     bed-squeak sample
Hat    x . x . x . x . x . x . x . x .
```

- In Nota, use **Nota Drum Rack** with the *Neon* or *Kompakt* kit plus custom samples.

## Bass and harmony

- **Harmony:** taken from the sampled hook; simple.
- **Bass:** minimal, often just the kick's low end.
- **Melody:** chopped vocals repeated in short stutters.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Neon* or *Kompakt* | |
| Vocal chops | `nota-sampler` (Slice) | short chops, `nota-sampler.voices` 1 |
| Stutters | `nota-beat-repeat` | `nota-beat-repeat.Grid` 1/16 |
| Effects samples | `nota-sampler` | squeaks, gunshots |
| Space | `nota-reverb` | short |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Sample-driven:** the kick pattern plus a vocal chop.

## Mix and loudness targets

- **Punchy kick,** bright chops.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −7 to −5 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Four-on-the-floor kick:** use the Jersey bounce pattern.
