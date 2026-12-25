---
name: hardstyle
description: How to write hardstyle in Nota with built-in devices - 150-160 BPM distorted, pitched kicks that carry the melody, reverse bass, euphoric supersaw leads, long breaks and a climax with a heavy drop.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [hardstyle, hard-dance, electronic, dance, euphoric]
targets:
  genre: hardstyle
---

# Hardstyle

Hard dance music from the Netherlands: a distorted, pitched kick that is also the bass, an
off-beat "reverse bass" tail in older styles, euphoric supersaw leads and long cinematic
breaks. Euphoric hardstyle is melodic; rawstyle is darker with screeching leads and harder
kicks.

## Tempo and feel

- **Tempo:** 150–160 BPM; 150 is the classic, 155 common. Meter 4/4.
- **Swing:** straight.
- **Feel:** relentless and anthemic; the kick is the main instrument.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 16–32 | Kick and percussion, for mixing |
| Break | 32–64 | Kick out; pads, a vocal, the melody on a piano or lead |
| Build | 16 | Snare roll, riser, the lead getting brighter |
| Climax / drop | 32 | Kick, the lead melody, full energy |
| Anti-climax (rawstyle) | 16–32 | Screeches and distorted kick patterns |
| Outro | 16–32 | Kick and percussion |

## Drums

```
Kick   x . . . x . . . x . . . x . . .     the distorted hardstyle kick on every beat
Clap   . . . . x . . . . . . . x . . .
OH     . . x . . . x . . . x . . . x .
CH     x x x x x x x x x x x x x x x x
Rev    . . x . . . x . . . x . . . x .     reverse bass on the off-beats (older style)
```

- **Kick:** the core. A punchy transient, then a long, heavily distorted pitched tail that
  follows the key (the tail drops in pitch). Built from a transient layer, a distorted body
  (synth or sampled kick through hard distortion) and an EQ shaping it.
- **Kick melody:** in the drop, the kick's pitch may follow the bassline; tune each kick to
  the chord root.
- In Nota, use **Nota Drum Rack** with the *Hyper*, *Titan* or *Foundry* kit as a starting
  point and build the kick with distortion and pitch (see Palette).

## Bass and harmony

- **Keys:** minor (F, G, A, B minor), often with a raised 7th in the melody (harmonic minor).
- **Chords:** epic 4-chord loops in the break: Am – F – C – G; Fm – D♭ – E♭ – Cm.
- **Bass:** the kick tail is the bass. No separate sub-bass in the drop.
- **Melody:** a memorable lead melody (8–16 bars), first on a piano in the break, then on a
  huge supersaw lead in the climax; vocals with heroic, anthemic lines.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Kick body | Nota Volt (sine with a fast pitch envelope) or a kick in `nota-sampler` | `nota-sampler.transposeSt` to tune the tail |
| Kick distortion | `nota-forge` on the kick | `nota-forge.routing` Serial, `nota-forge.stage[1].type` Fuzz, `nota-forge.stage[2].type` Tube, `nota-forge.amountDb` 25–30 |
| Kick shaping | `nota-eq-8` after distortion | cut 200–400 Hz mud, boost the "punch" around 1–2 kHz |
| Supersaw lead | Nota Volt (7-voice unison) or Nota Aurora | wide, bright, fast attack |
| Screeches (rawstyle) | Nota Operator (FM) with `nota-forge` | pitch bends, high modulation |
| Piano in the break | `nota-mosaic` with a piano program | `nota-mosaic.releaseMs` long |
| Pads | Nota Aurora or Nota Pentad | slow attack |
| Space | `nota-reverb` on a return | large hall on leads, `nota-reverb.Low Cut` 400 Hz |
| Echoes | `nota-delay` on a return | 1/8 dotted, `nota-delay.Ping-Pong` on |
| Lead ducking | `nota-compressor` keyed from the kick | on leads and pads, fast, release 80–120 ms |

## Plug-in alternatives

Nota's built-ins cover the palette. Kick-design plug-ins and supersaw synths are common in
the genre. No plug-in skill is required.

## Arrangement

- **Density:** in the climax, the kick, the lead (2–3 layers), pads and percussion.
- **Energy curve:** intro → long break → build → climax → (anti-climax) → outro.
- **Breaks:** long and cinematic, 32–64 bars, with the melody introduced quietly.
- **Builds:** pitch risers, snare rolls accelerating to 1/32, a vocal shout into the drop.

## Mix and loudness targets

- **Kick:** the loudest element by far; everything else ducks around it.
- **Low end:** the kick tail is the only content below 100 Hz; keep it mono.
- **Leads:** high-pass at 200–300 Hz; wide and bright.
- **Master:** heavy limiting with `nota-ceiling` at −1 dBTP.
- **Loudness:** −5 to −3 LUFS integrated for festival masters, −8 to −7 for streaming.
  Check with `nota-level`.

## Common mistakes

- **Weak kick:** without a powerful, distorted, tuned kick it is not hardstyle.
- **Kick out of key:** an untuned kick tail clashes with the melody.
- **Separate sub bass in the drop:** it fights the kick tail.
- **Short breaks:** the emotional melody needs time to build.
