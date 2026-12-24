---
name: r-and-b
description: How to write contemporary R&B in Nota with built-in devices - 60-100 BPM laid-back grooves, lush 7th and 9th chords, deep sub basses, layered vocal harmonies and runs, and a smooth, intimate mix.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [r-and-b, rnb, soul, vocal, neo-soul]
targets:
  genre: r-and-b
---

# R&B

Rhythm and blues in its contemporary form: smooth, sensual vocal music with lush extended
chords, laid-back grooves borrowed from hip-hop, deep basses and layered vocal harmonies with
runs and ad-libs. It ranges from 1990s new jack swing and slow jams to alternative and dark
modern R&B.

## Tempo and feel

- **Tempo:** 60–100 BPM; slow jams 60–75; uptempo 90–110. Trap-influenced R&B at 130–150 half-time.
- **Swing:** 55–62 % on 1/16 hats and percussion.
- **Feel:** smooth, intimate, laid-back; drums slightly behind the beat.

## Form

Verse–pre-chorus–chorus, 3–4 minutes.

| Section | Bars | What happens |
|---|---|---|
| Intro | 4 | Chords, a vocal ad-lib |
| Verse | 8–16 | Sparse beat, chords |
| Pre-chorus | 4–8 | Lift, harmonies enter |
| Chorus | 8 | Stacked vocals, full beat |
| Verse 2 / chorus | 16–24 | |
| Bridge | 8 | A key or chord change, vocal runs |
| Final chorus | 8–16 | Ad-libs over the chorus |

## Drums

```
Kick   x . . . . . . x . . x . . . . .
Snare  . . . . x . . . . . . . x . . .     snap or rim on 2 and 4
Hat    x . x x x . x . x . x x x . x .     swung, with small rolls
Perc   . . . . . . . . . . . . . . x .     finger snaps, shakers
```

- Soft, round kicks; finger snaps or rims rather than hard snares.
- In Nota, use **Nota Drum Rack** or **Nota Rhythm** with the *Neon* or *Velvet* kit, Swing 58 %.

## Bass and harmony

- **Keys:** minor and major with jazz colour (E♭, A♭, D♭, F minor).
- **Chords:** major 7, minor 7, minor 9, dominant 9 and 13, half-diminished; ii – V – I and
  neo-soul movements: Dm9 – G13 – Cmaj9 – A7♭9; Fmaj9 – Em7 – Am9 – Dm11.
- **Bass:** a deep sub or 808 with slides, or a melodic electric bass in neo-soul.
- **Melody:** smooth vocal lines with melisma (runs) on chord tones and extensions; stacked
  3–5-part harmonies in choruses; ad-libs between lines.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack or Nota Rhythm, kit *Neon* or *Velvet* | Swing 58 % |
| Rhodes | `nota-keys` | `nota-keys.model` Tine, `nota-keys.tremolo` slow, `nota-keys.hardnessPercent` 30 |
| Chord voicings | `nota-chord` | `nota-chord.type` maj7 or min7; `nota-chord.shifts` for 9ths and 11ths |
| Pads | Nota Aurora or Nota Pentad | warm, slow attack |
| Bass | Nota Volt (sine) or `nota-sampler` with an 808 | glide 40–80 ms |
| Vocal tuning | `nota-auto-shift` | natural, `nota-auto-shift.Speed` 30–60 ms |
| Vocal chain | `nota-compressor`, `nota-dynamic-eq` | smooth, de-essed |
| Width | `nota-chorus` on keys and backing vocals | `nota-chorus.mode` Ensemble, low mix |
| Space | `nota-reverb` and `nota-delay` | lush plate, 1/4 delay on ad-libs |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Density:** sparse verses (drums, keys, bass), lush choruses (pads, harmonies).
- **Vocal arrangement:** lead, doubles, harmonies, ad-libs — this is the main arrangement work.
- **Energy curve:** smooth rises; the bridge often changes key or chords.

## Mix and loudness targets

- **Vocal:** intimate and present, smooth top end; de-ess carefully.
- **Low end:** deep and warm; mono below 120 Hz.
- **Keys:** warm, cut 2–4 kHz under the vocal.
- **Master:** `nota-ceiling` at −1 dBTP after gentle bus compression.
- **Loudness:** −11 to −9 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Plain triads:** R&B lives on extended chords.
- **Hard drums:** keep them soft and swung.
- **Harsh vocals:** R&B vocals are smooth; tame sibilance.
- **Too many runs:** melisma in the right places, not on every word.
