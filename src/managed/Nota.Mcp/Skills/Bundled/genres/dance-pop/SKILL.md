---
name: dance-pop
description: How to write dance-pop in Nota with built-in devices - 115-128 BPM four-on-the-floor pop songs, club-ready drums, pumping synths, a big vocal chorus and a post-chorus drop or synth hook.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [dance-pop, pop, dance, electronic, club]
targets:
  genre: dance-pop
---

# Dance-Pop

Pop songs built for the dance floor: a four-on-the-floor beat, pumping sidechained synths, a
big vocal chorus and often a post-chorus with a synth or vocal-chop hook. It sits between pop
(song form, vocal first) and house or EDM (beat, sound design).

## Tempo and feel

- **Tempo:** 115–128 BPM; 120–124 is typical.
- **Swing:** straight or light (52–54 %) on hats.
- **Feel:** euphoric, glossy, driving.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | Filtered hook or beat |
| Verse | 8–16 | Kick and bass, sparse synths, vocal |
| Pre-chorus | 8 | Kick drops or halves; a build with risers and snare roll |
| Chorus | 8 | Full four-on-the-floor, big vocal hook |
| Post-chorus / drop | 8 | A synth lead or vocal chop hook, no lead vocal |
| Verse 2, pre, chorus, post | 8–16 each | |
| Bridge | 8 | Breakdown: pads and vocal |
| Final chorus and post | 16 | |
| Outro | 4–8 | |

## Drums

```
Kick   x . . . x . . . x . . . x . . .
Clap   . . . . x . . . . . . . x . . .
OH     . . x . . . x . . . x . . . x .
CH     x x x x x x x x x x x x x x x x
Snare  . . . . . . . . . . . . x x x x     a snare roll at the end of the pre-chorus
```

- In Nota, use **Nota Rhythm** or **Nota Drum Rack** with the *Kompakt* or *Neon* kit;
  *Mirrorball* for disco-flavoured dance-pop.

## Bass and harmony

- **Keys:** minor for euphoric-sad songs (A, F, G minor), major for upbeat ones.
- **Chords:** vi – IV – I – V and i – VI – III – VII loops; chords as off-beat stabs or
  sidechained pads.
- **Bass:** off-beat 1/8 notes (`. x` per beat) or octave-jumping disco basses.
- **Melody:** a chorus hook with a wide leap; the post-chorus hook is the same melody on a
  synth or a pitched vocal chop.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Rhythm or Nota Drum Rack, kit *Kompakt*, *Neon* or *Mirrorball* | straight |
| Chord stabs | Nota Volt or `nota-keys` with `nota-chord` | `nota-chord.type` min7 or maj7, short notes |
| Pumping pads | Nota Aurora with `nota-compressor` keyed from the kick | `nota-compressor.External Key` on, release 100–150 ms |
| Post-chorus lead | Nota Volt (supersaw or pluck) | unison, bright |
| Vocal chops | `nota-sampler` | slice a vocal; `nota-sampler.transposeSt` for melody |
| Bass | Nota Volt | Mono, short decay |
| Builds | `nota-auto-filter` on the music bus | `nota-auto-filter.Freq` rising over 8 bars |
| Vocal | `nota-auto-shift`, `nota-compressor`, `nota-dynamic-eq` | as in the `pop` skill |
| Space | `nota-reverb` and `nota-delay` on returns | plate and 1/8 dotted |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Density:** 4–6 in verses, 8–10 in choruses and post-choruses.
- **Energy curve:** verse → build → chorus → post-chorus drop; the bridge resets.
- **Builds:** take the kick out in the pre-chorus so the chorus kick lands.

## Mix and loudness targets

- **Kick:** punchy and steady; the sidechain pump is audible on pads and bass.
- **Vocal:** on top, bright, with de-essing.
- **Low end:** mono below 120 Hz.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −8 to −6 LUFS integrated; true peak ≤ −1 dBTP. Check with `nota-level`.

## Common mistakes

- **No pre-chorus contrast:** without dropping the kick, the chorus does not lift.
- **Missing post-chorus:** dance-pop expects a hook after the vocal chorus.
- **Club mix over song:** long DJ intros belong to house, not dance-pop.
