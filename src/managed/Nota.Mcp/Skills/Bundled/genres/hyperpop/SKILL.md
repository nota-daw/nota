---
name: hyperpop
description: How to write hyperpop in Nota with built-in devices - 140-170 BPM maximalist pop with pitched-up autotuned vocals, distorted 808s, bright supersaws, glitches, bitcrush and sudden genre switches.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [hyperpop, pop, electronic, glitch, maximalist]
targets:
  genre: hyperpop
---

# Hyperpop

Maximalist, exaggerated pop from the internet age: pitched-up, heavily autotuned vocals,
distorted 808 basses, bright and sugary synths, glitches and bitcrushing, sudden drops and
genre switches inside one song. It borrows from bubblegum pop, trap, EDM, emo and chiptune,
then pushes everything past the limit.

## Tempo and feel

- **Tempo:** 140–170 BPM (often felt half-time); some tracks 100–130.
- **Swing:** straight; trap-style hat rolls.
- **Feel:** chaotic, euphoric and emotional; loud, bright and playful.

## Form

Pop song form compressed into 2–3 minutes.

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | A glitchy vocal or a synth hook |
| Verse | 8–16 | Sparse beat, autotuned vocal |
| Pre-chorus | 4–8 | Build, filter, pitch rises |
| Chorus / drop | 8–16 | Full, distorted, maximal |
| Switch-up | 8–16 | A sudden genre change (drum and bass, emo guitar, chiptune) |
| Chorus | 8–16 | The biggest version |
| Outro | 2–8 | Abrupt end or a glitch |

## Drums

```
Kick   x . . . . . . . . . x . . . . .     trap-style kick (half-time feel)
Snare  . . . . . . . . x . . . . . . .     clap or snare on 3 (half-time)
Hat    x x x x x x x x x x x x r r r r     1/16 hats with 1/32 rolls (r)
808    x . . . . . . x . . x . . . . .     distorted 808 following the kick
```

- **Sounds:** hard, compressed, bright; snares pitched up; glitch cuts between sections.
- In Nota, use **Nota Rhythm** or **Nota Drum Rack** with the *Hyper* (hyperpop) kit; *Byte*
  (8-bit chip) for chiptune sections.

## Bass and harmony

- **Keys:** major keys for bubblegum moments, minor for emo moments; bright and simple.
- **Chords:** pop progressions with big, bright voicings: I – V – vi – IV (C – G – Am – F),
  vi – IV – I – V.
- **Bass:** a distorted 808 with glides, often clipping intentionally.
- **Melody:** catchy vocal hooks pitched up 3–7 semitones with hard autotune; synth leads
  doubling the vocal.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Rhythm or Nota Drum Rack, kit *Hyper* or *Byte* | straight, hat rolls |
| Hard autotune | `nota-auto-shift` on vocals | `nota-auto-shift.Speed` fastest, `nota-auto-shift.Amount` full, `nota-auto-shift.Formant Shift` up for the pitched-up sound |
| Pitched vocals | `nota-auto-shift` | `nota-auto-shift.Shift` +3…+7 semitones |
| 808 | `nota-sampler` with an 808 one-shot, or Nota Volt (sine with pitch envelope) | `nota-sampler.glideMs` 50–80, `nota-sampler.voices` mono |
| 808 distortion | `nota-forge` | `nota-forge.stage[1].type` Fuzz or Digital, `nota-forge.amountDb` 15–25 |
| Supersaws | Nota Volt (7-voice unison) or Nota Aurora | bright, wide |
| Bitcrush | `nota-crush` | `nota-crush.Bits` 4–8, `nota-crush.Rate` low, automated |
| Glitches | `nota-beat-repeat` | `nota-beat-repeat.Grid` 1/32, `nota-beat-repeat.Pitch` up, `nota-beat-repeat.Chance` 20 % |
| Chiptune | Nota Volt (square, pulse width) with `nota-arp` | `nota-arp.rate` 1/32 for chip arps |
| Space | `nota-reverb` and `nota-delay` | short, bright; delay throws |

## Plug-in alternatives

Nota's built-ins cover the palette. Pitch-correction plug-ins are a common addition. No
plug-in skill is required.

## Arrangement

- **Density:** very dense in choruses, sparse in verses; extreme contrast.
- **Energy curve:** fast changes; surprise is part of the style.
- **Switch-ups:** at least one abrupt change of genre, tempo feel or key.

## Mix and loudness targets

- **Loud and bright:** intentional clipping and distortion, but keep the vocal intelligible.
- **Vocals:** the loudest and brightest element; heavy compression.
- **Low end:** the distorted 808 mono below 120 Hz.
- **Master:** hard limiting with `nota-ceiling` at −1 dBTP.
- **Loudness:** −6 to −4 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Too polite:** hyperpop needs exaggeration in pitch, brightness and distortion.
- **Unreadable vocal:** chaos around the hook, but the hook must be clear.
- **Muddy 808 distortion:** distort the mids, keep the sub clean.
- **No contrast:** constant maximal density is tiring; use sparse verses.
