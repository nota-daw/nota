---
name: experimental-hip-hop
description: How to make experimental hip-hop in Nota with built-in devices - unconventional drums, noise and distortion, off-grid timing, abstract samples, abrupt changes and loud or lo-fi textures.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [experimental-hip-hop, hip-hop, abstract, noise, avant-garde]
targets:
  genre: experimental-hip-hop
---

# Experimental Hip-Hop

Hip-hop that breaks its own rules: off-grid, unquantised or abrasive drums, noise and heavy
distortion, abstract or unrecognisable samples, abrupt changes, odd structures and vocals
used as texture. Abstract hip-hop, industrial hip-hop and glitch hop all belong here.

## Tempo and feel

- **Tempo:** any (60–160); tempo shifts within tracks.
- **Swing:** irregular; deliberately off-grid ("drunk" timing).
- **Feel:** disorienting, intense or dreamlike.

## Form

Free; sections change abruptly; 1–5 minutes.

| Section | Length | What happens |
|---|---|---|
| Opening | short | A texture or noise |
| Verse | 8–24 bars | A broken beat |
| Shift | short | Abrupt change of beat, tempo or texture |
| Verse / hook | 8–24 bars | |
| Ending | short | A cut or a collapse into noise |

## Drums

```
Kick   x . . . . x . . . . . x . . . .     off-grid placements
Snare  . . . . x . . . . . . . . x . .     displaced snares
Noise  x . . x . . . . x . . . . . x .     distorted hits, found sounds
```

- Unquantised, distorted, or made from found sounds.
- In Nota, use **Nota Drum Rack** with the *Foundry* or *Byte* kit, then `nota-forge` and
  `nota-crush` on the bus; `nota-random` (`nota-random.timingMaxMs` 20–40) for drunk timing.

## Bass and harmony

- **Harmony:** atonal, dissonant, or one drone.
- **Bass:** distorted, sub drones, or none.
- **Melody:** abstract; vocal chops, pitched noise.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Foundry* or *Byte* | |
| Distortion | `nota-forge` | `nota-forge.amountDb` high, `nota-forge.stage[1].type` Digital |
| Bitcrush | `nota-crush` | `nota-crush.Bits` 4–6 |
| Glitches | `nota-beat-repeat` | `nota-beat-repeat.Chance` 40 % |
| Textures | Nota Grain, `nota-sampler` | granular scans of samples |
| Timing | `nota-random` | |
| Space | `nota-reverb`, `nota-delay` | `nota-delay.Freeze`, `nota-reverb.Freeze` |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Surprise:** contrast and abrupt changes.
- **Still a voice:** the vocal anchors the chaos.

## Mix and loudness targets

- **Intentional harshness,** but the vocal readable.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −10 to −6 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Random without intent:** keep a motif or a voice to follow.
