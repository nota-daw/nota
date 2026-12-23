---
name: progressive-house
description: How to write progressive house in Nota with built-in devices - 122-128 BPM, long evolving builds, layered arpeggios and pads, emotional minor progressions and slow filter journeys.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [house, progressive-house, electronic, dance, melodic]
targets:
  genre: progressive-house
---

# Progressive House

House that tells a story over a long track: layers enter one at a time, arpeggios and pads
evolve under slow filter movement, and emotional minor chords lead to a big breakdown and a
cathartic return. The 1990s UK style is deep and hypnotic; the 2010s festival style has
bigger breakdowns and lead melodies. Both depend on patience and gradual change.

## Tempo and feel

- **Tempo:** 122–128 BPM (festival style 126–128). Meter 4/4.
- **Swing:** little or none (50–52 %); the arpeggios drive the groove.
- **Feel:** rolling, hypnotic and emotional; never abrupt.

## Form

Long — 6–9 minutes in the extended mix.

| Section | Bars | What happens |
|---|---|---|
| Intro | 32 | Kick, hats, a percussion loop; a filtered arp enters |
| Build 1 | 32 | Bass, more arp layers, the pad; filters open slowly |
| Breakdown | 32 | Kick out; pad, chords and the lead melody alone, then a long build |
| Climax | 32 | Everything with the melody, filters fully open |
| Second groove | 16–32 | A layer drops out; a new arp variation |
| Outro | 32 | Layers leave one at a time |

Introduce or remove one element every 8–16 bars; automate filters over 16–64 bars.

## Drums

```
Kick   x . . . x . . . x . . . x . . .
Clap   . . . . x . . . . . . . x . . .
OH     . . x . . . x . . . x . . . x .
CH     x . x x x . x x x . x x x . x x     light 1/16 hats
Ride   x . x . x . x . x . x . x . x .     in the climax only
```

- **Kick:** solid and round; not overpowering the melodic layers.
- **Builds:** long snare rolls (8–16 bars) that accelerate, with rising noise and filter.
- In Nota, use **Nota Rhythm** with *Kompakt* or *Volta*; add a ride in the climax.

## Bass and harmony

- **Keys:** minor (A, D, E, F♯ minor).
- **Chords:** emotional minor loops of 4 chords, 2 bars each in the breakdown:
  - Am – F – C – G (i – VI – III – VII);
  - F♯m – D – A – E;
  - Dm – B♭ – F – C with sus4 passing chords.
- **Arpeggios:** the core texture — 1/16 arps of the chord tones over 1–2 octaves, layered
  (a plucky one and a soft one), filtered and delayed.
- **Bass:** rolling 1/16 or off-beat 1/8 bass following the chord roots; mono.
- **Melody:** a simple, singable lead in the breakdown and climax; long notes over the chords.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Rhythm, kit *Kompakt* or *Volta* | Swing 50–52 % |
| Arpeggios | `nota-arp` in front of Nota Volt or Nota Aurora | `nota-arp.rate` 1/16, `nota-arp.order` up or up-down, `nota-arp.octaves` 2, `nota-arp.gatePercent` 40–60 |
| Chords for the arp | `nota-chord` | `nota-chord.type` minor shapes, `nota-chord.spreadPercent` 30 |
| Pads | Nota Aurora or Nota Pentad | slow attack, long release, low-pass movement |
| Lead | Nota Volt (supersaw-like unison) or Nota Aurora | unison stack, glide short |
| Bass | Nota Volt | Mono, rounded saw, low-pass 400–800 Hz |
| Filter journeys | `nota-auto-filter` on arps and pads | automate `nota-auto-filter.Freq` over 16–64 bars |
| Movement | `nota-phaser` on the pad | `nota-phaser.sync` on, `nota-phaser.division` 4/1, `nota-phaser.mixPercent` 30 |
| Space | `nota-reverb` on a return | hall, `nota-reverb.Decay` long, `nota-reverb.Low Cut` 300 Hz |
| Echoes | `nota-delay` on a return | 1/8 dotted, `nota-delay.Feedback` 40 %, `nota-delay.Ping-Pong` on |
| Pump | `nota-compressor` keyed from the kick on pads and arps | gentle, release 150 ms |

## Plug-in alternatives

Nota's built-ins cover the whole palette. A wavetable or supersaw synth plug-in can replace
Nota Aurora for leads and pads. No plug-in skill is required.

## Arrangement

- **Density:** grows from 3 to 9–10 elements at the climax.
- **Energy curve:** a long, steady rise to the breakdown, a long build, a climax, then a slow
  release. The breakdown is the emotional centre.
- **Automation:** filter cutoff, reverb send, delay feedback and layer volumes move
  continuously.

## Mix and loudness targets

- **Space:** wide pads and arps, mono low end below 120 Hz (`nota-utility.Mono Below`).
- **Clarity:** many layers — give each arp its own band with `nota-eq-8`; high-pass pads at 200 Hz.
- **Master:** bus glue 2:1, `nota-ceiling` at −1 dBTP.
- **Loudness:** −9 to −7 LUFS integrated for clubs, −10 to −9 for streaming. Check with
  `nota-level`.

## Common mistakes

- **Changing too fast:** progressive means gradual; avoid 4-bar sections.
- **No breakdown:** the long breakdown and return carry the emotion.
- **Muddy layers:** many pads and arps in the same range; carve them.
- **Static filters:** without slow automation the layers sound flat.
