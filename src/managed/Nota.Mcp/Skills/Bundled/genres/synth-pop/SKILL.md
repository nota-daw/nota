---
name: synth-pop
description: How to write synth-pop in Nota with built-in devices - 100-130 BPM drum-machine beats, analog and digital poly synths, sequenced basses, catchy synth riffs and cool, emotive vocals.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [synth-pop, 80s, new-wave, pop, electronic]
targets:
  genre: synth-pop
---

# Synth-Pop

Pop songs played on synthesizers and drum machines: sequenced basses, catchy synth riffs,
poly pads and cool, emotive vocals. Born with early-1980s new wave and revived ever since; the
sound ranges from cold and minimal to lush and bright.

## Tempo and feel

- **Tempo:** 100–130 BPM.
- **Swing:** straight; machine precision.
- **Feel:** melancholic yet danceable.

## Form

Verse–chorus, 3:30–4:30 minutes, with an instrumental synth hook between sections.

| Section | Bars | What happens |
|---|---|---|
| Intro | 8 | The synth riff |
| Verse | 16 | Drum machine, sequenced bass, vocal |
| Chorus | 8–16 | Pads, the vocal hook |
| Instrumental | 8 | The synth riff again |
| Verse / chorus | 24–32 | |
| Bridge | 8 | |
| Chorus / outro | 16 | |

## Drums

```
Kick   x . . . x . . . x . . . x . . .     or a rock pattern x . . . . . . . x . x . . . . .
Snare  . . . . x . . . . . . . x . . .     big snare or clap with gated reverb
Hat    x . x . x . x . x . x . x . x .
```

- In Nota, use **Nota Rhythm** or **Nota Drum Rack** with the *Linnwood* (80s PCM machine) or
  *Micron* kit.

## Bass and harmony

- **Keys:** minor and major with modal mixture.
- **Chords:** i – VI – III – VII, I – V – vi – IV; sustained pad chords.
- **Bass:** sequenced 1/8 or 1/16 notes on the root, from an analog-style synth.
- **Melody:** a synth riff as the instrumental hook; a cool, steady vocal, often doubled an
  octave lower.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Rhythm or Nota Drum Rack, kit *Linnwood* or *Micron* | straight |
| Sequenced bass | `nota-arp` in front of Nota Volt | `nota-arp.rate` 1/8 or 1/16, `nota-arp.order` as-played |
| Poly pads | Nota Pentad or Nota Volt | saw or pulse, slow attack |
| Digital bells | Nota Operator (FM) | bright electric-piano and bell tones |
| Riff lead | Nota Volt (square or pulse) | short glide |
| Width | `nota-chorus` | `nota-chorus.mode` Classic |
| Gated snare | `nota-reverb` then `nota-shutter` | as in the `synthwave` skill |
| Echoes | `nota-delay` | 1/8 dotted |
| Space | `nota-reverb` | hall on pads and vocals |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Density:** 4–7 synth layers, each in its own register.
- **Energy curve:** pop-like; the synth riff returns between sections.

## Mix and loudness targets

- **Clean and precise:** clear separation between synths.
- **Low end:** the sequenced bass mono below 120 Hz.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −10 to −8 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Guitar-driven arrangement:** synth-pop is synths first.
- **Muddy pads:** too many sustained layers; keep pads simple.
- **No instrumental hook:** the synth riff is as important as the chorus.
