---
name: thrash-metal
description: How to write thrash metal in Nota with built-in devices - 160-250 BPM fast palm-muted tremolo riffs, skank and double-kick beats, tight high-gain guitars, shouted vocals and shredding solos.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [thrash-metal, metal, speed, guitar, 80s]
targets:
  genre: thrash-metal
---

# Thrash Metal

Fast, aggressive metal from the 1980s: rapid palm-muted riffs, skank and double-kick beats,
tight high-gain guitars, shouted vocals and chaotic, shredding solos.

## Tempo and feel

- **Tempo:** 160–250 BPM; half-time breakdowns for contrast.
- **Swing:** straight.
- **Feel:** aggressive, precise, relentless.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 8–16 | A riff or a clean intro |
| Verse | 16 | Fast riff, skank beat |
| Chorus | 8 | Shouted hook |
| Verse / chorus | 24 | |
| Breakdown | 8 | Half-time, mosh riff |
| Solo | 16 | |
| Final verse / chorus | 16 | |

## Drums

The **skank beat** (1/8 notes, kick and snare alternating):

```
Kick   x . . . x . . . x . . . x . . .
Snare  . . x . . . x . . . x . . . x .
Hat    x . x . x . x . x . x . x . x .     crash-ride
Dbl    x x x x x x x x x x x x x x x x     double-kick 1/16 in sections
```

- In Nota, use **Nota Drum Rack** with the *Brass Room* or *Foundry* kit; tight kicks.

## Bass and harmony

- **Keys:** E minor (low E), Phrygian, chromatic.
- **Riffs:** palm-muted 1/16 on the low string with power-chord stabs; chromatic runs.
- **Bass:** doubles the riffs.
- **Melody:** shouted, rhythmic vocals.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Brass Room* or *Foundry* | tight, double kick |
| Rhythm guitars | recorded, 2–4 takes, through `nota-valve` | `nota-valve.Model` Heavy (5), `nota-valve.Gain` 7, `nota-valve.Middle` 4, `nota-valve.Gate` on |
| Tightening | `nota-eq-8` before the amp | cut below 120 Hz before distortion |
| Leads | `nota-valve` | Lead (4), `nota-delay` short |
| Bass | recorded bass through `nota-valve` | Bass (6), audible pick attack |
| Vocal | `nota-compressor`, `nota-forge` | |
| Space | `nota-reverb` | short room |

## Plug-in alternatives

Nota's built-ins cover amp and effects. No plug-in skill is required.

## Arrangement

- **Speed changes:** fast sections against half-time breakdowns.
- **Tight unisons:** guitars, bass and kick together.

## Mix and loudness targets

- **Tight low end:** high-pass guitars at 80–100 Hz; kick click at 3–5 kHz.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −9 to −7 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Too much gain:** palm mutes lose definition.
- **Sloppy timing:** thrash requires precision.
