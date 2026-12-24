---
name: trap
description: How to write trap in Nota with built-in devices - 130-170 BPM half-time beats, rolling hi-hat triplets and 1/32 rolls, long gliding 808s, sparse dark melodies and a loud, low-heavy mix.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [trap, hip-hop, rap, 808, southern]
targets:
  genre: trap
---

# Trap

Southern US hip-hop that took over pop: a half-time beat at a fast tempo, hi-hats that roll in
triplets and 1/32 notes, long distorted 808 basses that glide between notes, and sparse, dark
melodies (bells, plucks, pianos, choirs). Drill, rage and plugg are close relatives.

## Tempo and feel

- **Tempo:** 130–170 BPM written, felt at half-time (65–85). 140 and 150 are common.
- **Swing:** straight; groove comes from hat rolls and kick placement.
- **Feel:** dark, heavy and bouncy.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | Melody alone, often filtered; a producer tag |
| Hook | 8 | Full beat, the hook |
| Verse | 16 | Beat with variations, fewer melodic layers |
| Hook | 8 | |
| Verse 2 | 16 | |
| Hook / outro | 8 | |

## Drums

Grid: one half-time bar as sixteen 1/16 steps at 140 BPM.

```
Kick   x . . . . . . . . . x . . . . .     sparse kicks, often doubled by the 808
Snare  . . . . . . . . x . . . . . . .     clap or snare on beat 3 (half-time)
Hat    x . x . x . x . x . x . x x x x     1/8 hats with 1/16, 1/16T and 1/32 rolls
OH     . . . . . . . . . . . . . . x .
```

- **Hat rolls:** change rate inside a bar (1/8 → 1/16T → 1/32), with pitch and velocity ramps.
- **Snare:** layered clap and snare; a rim or snap on ghost positions.
- In Nota, use **Nota Drum Rack** or **Nota Rhythm** with the *Neon* (modern, tuned 808) kit.
  `nota-arp` step lanes can write ratchets for rolls (`nota-arp.step[13].ratchet` 2–4).

## Bass and harmony

- **Keys:** minor, Phrygian and harmonic minor (C, F, G♯ minor).
- **Harmony:** sparse 2–4 bar loops; minor triads, diminished moves, dark pads or choirs.
- **808:** a long, tuned sine with distortion, following the kick rhythm and gliding between
  notes (glide 40–100 ms); the main bass.
- **Melody:** short, repeated motifs on bells, plucks, flutes, pianos or synths; often with
  a counter-melody. Rappers use triplet flows; leave space.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack or Nota Rhythm, kit *Neon* | straight, hat rolls |
| 808 | `nota-sampler` with an 808 one-shot | `nota-sampler.voices` mono, `nota-sampler.glideMs` 60–100, `nota-sampler.releaseMs` long |
| 808 distortion | `nota-forge` | `nota-forge.routing` Multiband, mids driven for audibility on phones |
| Bells and plucks | `nota-physical` or Nota Operator | bright, short |
| Dark pads and choirs | Nota Aurora or `nota-mosaic` with a choir multisample | slow attack |
| Melody variations | `nota-scale` | `nota-scale.scale` minor or phrygian |
| Vocal | `nota-auto-shift` | key set, `nota-auto-shift.Speed` fast for the modern autotune sound |
| Space | `nota-reverb` and `nota-delay` | wide reverbs on melodies; 1/8 dotted delays |
| Melody lo-fi | `nota-vintage` | `nota-vintage.Wow` for detuned melodies |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Density:** drums, 808, 1–3 melodic layers.
- **Variation:** change hat patterns every 4 bars; drop the 808 or drums for a beat before the hook.
- **Hook vs verse:** add a melodic layer or a counter-melody in hooks.

## Mix and loudness targets

- **808:** the loudest low element; mono, tuned, with harmonics at 100–300 Hz for small speakers.
- **Kick and 808:** either the 808 replaces the kick's low end or the kick is short and clicky.
- **Hats:** crisp, panned slightly; not harsh.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −7 to −5 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **808 out of tune:** tune it to the key and check glides.
- **Static hats:** without rolls and variation the beat feels dead.
- **Too much melody:** leave space for the vocal.
- **Clashing kick and 808:** pick one to own the sub.
