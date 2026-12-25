---
name: trance
description: How to write trance in Nota with built-in devices - 132-140 BPM, rolling off-beat bass, supersaw chords and leads, gated pads, long breakdowns and euphoric builds.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [trance, electronic, dance, uplifting, melodic]
targets:
  genre: trance
---

# Trance

Euphoric, melodic dance music: a driving four-on-the-floor beat, a rolling off-beat bass,
big supersaw chords and leads, trance gates on pads, and long breakdowns that build to an
emotional climax. Uplifting trance is bright and major-tinged, progressive trance darker and
more hypnotic, psytrance faster with a rolling 1/16 bass.

## Tempo and feel

- **Tempo:** 132–140 BPM (uplifting 136–140; progressive 128–134; psytrance 140–148). 4/4.
- **Swing:** straight.
- **Feel:** driving and euphoric; tension and release on a large scale.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 32 | Kick, hats, bass; for mixing |
| Build | 16–32 | Percussion, arps, the pad and a hint of the lead |
| Breakdown | 32 | Kick out; chords, pads, the lead melody alone, a piano or strings |
| Build-up | 16 | Snare roll, riser, rising filter, the lead filtered |
| Climax | 32 | Full kit, supersaw lead and chords, the melody |
| Outro | 32 | Back to drums and bass |

## Drums

```
Kick   x . . . x . . . x . . . x . . .
Clap   . . . . x . . . . . . . x . . .
OH     . . x . . . x . . . x . . . x .
CH     x x x x x x x x x x x x x x x x
Ride   x . x . x . x . x . x . x . x .     climax
```

- **Kick:** punchy, short tail, tuned to the key.
- **Build-ups:** a snare roll accelerating 1/4 → 1/8 → 1/16 → 1/32 over 8–16 bars, with
  pitch rising, a noise riser and a reverse crash into the climax.
- In Nota, use **Nota Rhythm** with *Volta* or *Kompakt*; layer a crash on the climax.

## Bass and harmony

- **Keys:** minor (A, F, G, B minor); uplifting tracks borrow major chords.
- **Chords:** 4-chord progressions, 2 bars each, in the breakdown and climax:
  - Am – F – C – G (i – VI – III – VII);
  - Fm – D♭ – A♭ – E♭;
  - Bm – G – D – A with suspended passing chords.
- **Bass:** the trance roll — 1/16 notes on the off-beats (`. x x x` per beat, the kick on
  the first) following the chord roots; or 1/8 off-beat for progressive trance. Mono.
- **Melody:** a memorable lead of 8–16 bars with wide intervals, played on a bright
  supersaw; often doubled by a pluck and a piano in the breakdown.
- **Gated pads:** pads chopped into 1/16 rhythms by a trance gate.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Rhythm, kit *Volta* or *Kompakt* | straight |
| Supersaw lead and chords | Nota Volt (7-voice unison) or Nota Aurora | wide stereo spread, low-pass open, fast attack |
| Trance gate | `nota-shutter` on a pad | `nota-shutter.Pattern Target` Volume, `nota-shutter.Pattern Sync` on, `nota-shutter.Pattern Steps` 16 |
| Arps | `nota-arp` in front of a pluck | `nota-arp.rate` 1/16, `nota-arp.order` up-down, `nota-arp.octaves` 2 |
| Rolling bass | Nota Volt | Mono, short decay, the 1/16 off-beat pattern |
| Breakdown piano | `nota-mosaic` with a piano program | `nota-mosaic.releaseMs` long, pedal |
| Width | `nota-chorus` on chords | `nota-chorus.mode` Ensemble, `nota-chorus.mixPercent` 25 |
| Space | `nota-reverb` on a return | large hall, `nota-reverb.Decay` long, `nota-reverb.Low Cut` 300 Hz |
| Echoes | `nota-delay` on a return | 1/8 dotted, `nota-delay.Ping-Pong` on, `nota-delay.Feedback` 40 % |
| Build filter | `nota-auto-filter` on the music bus | automate `nota-auto-filter.Freq` up over the build |
| Pump | `nota-compressor` keyed from the kick | on bass, pads and leads, release 100–150 ms |

## Plug-in alternatives

Nota's built-ins cover the whole palette. A dedicated supersaw or wavetable synth plug-in is
popular for leads. No plug-in skill is required.

## Arrangement

- **Density:** 6–10 elements in the climax; the breakdown strips to 2–4.
- **Energy curve:** groove → build → long breakdown → huge build → climax → release.
- **Breakdown:** introduce the melody quietly first (piano or pluck), then on the supersaw.
- **Ear candy:** reverse crashes, white-noise sweeps, pitch risers, delay throws.

## Mix and loudness targets

- **Supersaws:** wide and bright; high-pass at 150–200 Hz so the bass stays clean.
- **Low end:** kick and bass mono below 120 Hz; sidechain bass, pads and leads to the kick.
- **Highs:** bright overall, but tame 2–4 kHz harshness in stacked supersaws.
- **Master:** `nota-ceiling` at −1 dBTP after bus compression.
- **Loudness:** −8 to −6 LUFS integrated for clubs, −9 to −8 for streaming. Check with
  `nota-level`.

## Common mistakes

- **Weak melody:** trance lives on its melody; it must be memorable and simple.
- **Short breakdown:** the emotional payoff needs 16–32 bars of build.
- **Thin supersaws:** a single saw voice will not carry the climax; stack and widen.
- **No sidechain:** the pumping is part of the sound.
