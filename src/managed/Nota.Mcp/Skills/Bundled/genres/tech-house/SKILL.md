---
name: tech-house
description: How to write tech house in Nota with built-in devices - 124-128 BPM rolling four-on-the-floor, tight percussion grooves, a punchy rolling bassline, sparse stabs and vocal chops.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [house, tech-house, techno, electronic, dance, club]
targets:
  genre: tech-house
---

# Tech House

House groove with techno's drive and minimalism: a punchy kick, a rolling bassline that
carries the track, busy, tight percussion, and very few chords. Energy comes from the
bass-and-drums groove, from small variations and from vocal snippets rather than from melody.

## Tempo and feel

- **Tempo:** 124–128 BPM; 126 is typical. Meter 4/4.
- **Swing:** 52–56 % on 1/16 percussion; the kick and bass grid stay straight or very lightly swung.
- **Humanise:** small velocity changes on hats and percussion (±6–10).
- **Feel:** tight, bouncy and hypnotic; the groove has to work with drums and bass alone.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 32 | Kick, hats, percussion; bass teased after 16 bars |
| Groove A | 32 | Full bassline, percussion layers, a vocal snippet |
| Breakdown | 16 | Kick out; a stab, a filtered loop, a vocal hook |
| Build | 8 | Snare or percussion roll, filter rising |
| Groove B (drop) | 32 | The full groove with the hook or a new percussion layer |
| Outro | 32 | Strip back for mixing out |

Something changes every 8 bars: a percussion layer, a bass variation, a filter or effect move.

## Drums

```
Kick   x . . . x . . . x . . . x . . .
Clap   . . . . x . . . . . . . x . . .
OH     . . x . . . x . . . x . . . x .
CH     x x x x x x x x x x x x x x x x     tight 1/16 hats, velocity pattern 90 50 70 50
Perc1  . . . x . . x . . . . x . . x .     rim, woodblock or bongo, syncopated
Perc2  . . . . . . . . . . x . . . . .     a sparse shaker or snap
```

- **Kick:** punchy, short and loud, with a strong click around 2–4 kHz; tuned near the root.
- **Percussion:** the main source of groove — 2–4 syncopated layers that interlock; each
  change every 8–16 bars.
- **Fills:** a percussion roll or a reversed hit into a new section; avoid big snare builds.
- In Nota, use **Nota Rhythm** with the *Kompakt* or *Pixel* (minimal) kit; tighten decays.

## Bass and harmony

- **Keys:** minor (F, G, A minor); harmony is minimal — often one note or one chord.
- **Bass:** the lead instrument. A short, punchy, rolling bass on 1/16 off-beats that avoids
  the kick, with octave jumps and a pitch drop or filter pluck. Typical rhythm per beat:
  `. x . x` (the "and" and the "a"). Mono, 40–150 Hz, with mid harmonics at 300–800 Hz.
- **Chords:** rare; one stab (a minor 7th or a sus chord) on an off-beat, filtered.
- **Melody:** vocal chops and spoken phrases, a short synth stab motif, a percussive pluck.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Rhythm, kit *Kompakt* or *Pixel* | short decays, Swing 54 % |
| Bass | Nota Volt, saw or square through a 24 dB low-pass | Mono, fast filter envelope, a little glide |
| Bass grit | `nota-forge` on the bass | `nota-forge.routing` Multiband, `nota-forge.stage[2].drivePercent` 40 (mids only) |
| Stabs | Nota Volt or Nota Operator | short, filtered with `nota-auto-filter` |
| Vocal chops | `nota-sampler` | `nota-sampler.trimSilence`, `nota-sampler.releaseMs` short |
| Glitch moments | `nota-beat-repeat` on a vocal or percussion | `nota-beat-repeat.Chance` low, `nota-beat-repeat.Grid` 1/16 |
| Space | `nota-reverb` on a return | short room, `nota-reverb.Low Cut` 400 Hz |
| Echoes | `nota-delay` on a return | 1/16 or 3/16 synced, low feedback |
| Pump | `nota-compressor` keyed from the kick | light, release 80–120 ms |

## Plug-in alternatives

Nota's built-ins cover the whole palette. A dedicated bass synth plug-in can replace Nota Volt
for the bassline. No plug-in skill is required.

## Arrangement

- **Density:** 6–9 elements in the groove, most of them percussion.
- **Energy curve:** long, flat plateaus with small lifts; one main breakdown.
- **Variation:** change a percussion layer, the bass rhythm or a filter every 8 bars; add a
  vocal snippet every 16–32.
- **Tension:** a filter closing on the bass, a held vocal note, a snare-less build.

## Mix and loudness targets

- **Kick and bass:** the kick owns 50–60 Hz and the click; the bass sits 60–120 Hz and
  around the kick in time. Sidechain or `nota-dynamic-eq` keyed from the kick on the bass.
- **Percussion:** panned wide (±30–70 %), high-passed at 300–500 Hz.
- **Master:** `nota-ceiling` at −1 dBTP after a light bus compressor.
- **Loudness:** −7 to −6 LUFS integrated for clubs, −9 to −8 for streaming; true peak ≤ −1 dBTP.
  Check with `nota-level`.

## Common mistakes

- **Too many chords:** tech house lives on bass and percussion; harmony stays minimal.
- **Busy bass on the kick:** the bass must leave the beat to the kick.
- **Static percussion:** the same loop for 64 bars without a change.
- **Big EDM builds and drops:** keep tension small and groove-based.
