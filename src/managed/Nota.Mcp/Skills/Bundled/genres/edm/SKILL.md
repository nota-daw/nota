---
name: edm
description: How to write mainstream EDM (big room and festival progressive) in Nota with built-in devices - 124-130 BPM build-ups, drops with huge leads, supersaws, risers, sidechain and loud festival masters.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [edm, electronic, big-room, festival, dance]
targets:
  genre: edm
---

# Electronic / EDM

Mainstream electronic dance music made for festivals: big build-ups, drops with a huge lead
or a punchy synth riff, supersaws, risers and heavy sidechain. Big room, festival progressive
house and electro house are its core; future bass and melodic dubstep are close relatives.
For specific club genres see `house`, `techno`, `trance`, `dubstep` and `drum-and-bass`.

## Tempo and feel

- **Tempo:** 124–130 BPM (big room 126–128); future bass 140–160 half-time.
- **Swing:** straight.
- **Feel:** euphoric, explosive, anthemic.

## Form

Radio edit 3 minutes; extended mix 4–5.

| Section | Bars | What happens |
|---|---|---|
| Intro | 8–16 | Drums or a filtered hook |
| Verse / breakdown | 16 | Vocal, chords, no kick |
| Build-up | 8–16 | Snare roll, riser, rising filter, a vocal "drop" line |
| Drop | 16 | Kick, bass and the lead hook |
| Breakdown | 16 | Vocal, chords |
| Build-up 2 | 8–16 | |
| Drop 2 | 16 | Variation of the drop |
| Outro | 8 | |

## Drums

```
Kick   x . . . x . . . x . . . x . . .     a huge, punchy kick
Clap   . . . . x . . . . . . . x . . .
OH     . . x . . . x . . . x . . . x .
Snare  x . . . x . . . x . x . x x x x     build-up roll: 1/4 → 1/8 → 1/16 → 1/32
```

- Big room drops use tom-like kick patterns and a short, punchy lead.
- In Nota, use **Nota Rhythm** or **Nota Drum Rack** with the *Kompakt*, *Neon* or *Titan*
  kit (for impacts and percussion).

## Bass and harmony

- **Keys:** minor (F, G, A minor).
- **Chords:** i – VI – III – VII and vi – IV – I – V; supersaw chords in breakdowns.
- **Bass:** off-beat or rolling bass in drops; a reese or a pitched sub.
- **Melody:** the drop lead — a simple, rhythmic riff of 2–4 bars repeated; vocal hooks in
  breakdowns; a pitched vocal chop in future bass.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Rhythm or Nota Drum Rack, kit *Kompakt*, *Neon* or *Titan* | straight |
| Supersaw chords and leads | Nota Volt (7-voice unison) or Nota Aurora | wide, bright |
| Big room lead | Nota Volt (detuned square and saw) with `nota-forge` | short decay, `nota-forge.amountDb` 10 |
| Risers | Nota Volt noise through `nota-auto-filter` | `nota-auto-filter.Freq` rising over the build |
| Build effects | `nota-beat-repeat` | stutters in the last bar of the build |
| Sidechain pump | `nota-compressor` keyed from the kick, or `nota-shutter` pattern | heavy, release 100–150 ms |
| Bass | Nota Volt | Mono, off-beat |
| Vocal | `nota-auto-shift`, `nota-compressor` | |
| Space | `nota-reverb` and `nota-delay` | big hall on leads in breakdowns, drier in drops |

## Plug-in alternatives

Nota's built-ins cover the palette. Supersaw and wavetable synth plug-ins are popular for
leads. No plug-in skill is required.

## Arrangement

- **Density:** drops: kick, bass, 2–3 lead layers; breakdowns: chords and vocal.
- **Energy curve:** breakdown → build → drop, twice; maximum contrast.
- **Before the drop:** a bar of silence or a vocal line, then the kick and lead land together.

## Mix and loudness targets

- **Kick:** dominant; everything ducks under it.
- **Leads:** wide and bright, high-passed at 150–200 Hz.
- **Low end:** mono below 120 Hz.
- **Master:** heavy limiting with `nota-ceiling` at −1 dBTP.
- **Loudness:** −6 to −4 LUFS integrated for festival masters, −8 for streaming. Check with
  `nota-level`.

## Common mistakes

- **Weak drop:** the drop must contrast strongly with the build.
- **Muddy supersaws:** stacked saws need high-pass and careful EQ.
- **No sidechain:** the pump is part of the genre sound.
- **Build-up too short:** 8–16 bars is the norm.
