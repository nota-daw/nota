---
name: electro
description: How to write electro in Nota with built-in devices - 110-135 BPM syncopated drum-machine funk, robotic basslines, vocoder vocals, sci-fi synth stabs and a dry, punchy machine sound.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [electro, electro-funk, electronic, drum-machine, breakbeat]
targets:
  genre: electro
---

# Electro

Machine funk: syncopated drum-machine beats, robotic synth basslines, vocoder vocals and
sci-fi synth stabs. Early-1980s electro-funk merged funk with drum machines and synthesizers;
Detroit and Drexciya-style electro is darker and more futuristic; modern electro keeps the
syncopated drums with harder sounds.

## Tempo and feel

- **Tempo:** 110–135 BPM; classic electro-funk 110–120, Detroit electro 125–135. Meter 4/4.
- **Swing:** light (52–56 %) or straight.
- **Feel:** robotic and funky at the same time; precise machine timing.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 8–16 | Drum machine alone |
| Groove | 16 | Bassline, stabs |
| Vocoder / hook | 16 | Vocoder vocal or the main riff |
| Break | 8 | Drums only or a breakdown of percussion |
| Groove | 16–32 | Variations |
| Outro | 8–16 | Drum machine |

## Drums

```
Kick   x . . . . . . x . . x . . . . .     syncopated kick
Snare  . . . . x . . . . . . . x . . .     a snappy clap or snare on 2 and 4
CH     x x x x x x x x x x x x x x x x     machine 1/16 hats with accents
Cowbl  . . . x . . . . . . x . . . . .     cowbell or rim
Tom    . . . . . . . . . . . . . x . x     tom and conga hits
```

- **Sounds:** analog drum machine kicks with a long boom, sharp claps, metallic hats.
- In Nota, use **Nota Rhythm** with the *Circuit* (electro box) or *Micron* kit.

## Bass and harmony

- **Keys:** minor and Phrygian, often one chord.
- **Bass:** a syncopated, robotic synth bass — short notes, octave jumps and slides —
  locked to the kick; square or saw with a filter envelope.
- **Harmony:** minor stabs, sci-fi chords, string-machine pads in Detroit electro.
- **Melody:** vocoder vocals, robotic phrases, short arpeggios, laser-like zaps.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Rhythm, kit *Circuit* or *Micron* | straight or 52 % swing |
| Bass | Nota Volt (square, 24 dB low-pass) | short decay, filter envelope, glide on slides |
| Vocoder vocals | Nota Vocoder | carrier from Nota Volt chords, modulator a voice |
| Robotic pitch | `nota-auto-shift` on vocals | `nota-auto-shift.Speed` fastest (0 ms), `nota-auto-shift.Amount` 1.0 |
| Stabs and zaps | Nota Operator (FM) or Nota Volt | fast pitch envelope for zaps |
| Arps | `nota-arp` | `nota-arp.rate` 1/16, `nota-arp.order` up |
| Grit | `nota-crush` on drums | `nota-crush.Bits` 10–12, light |
| Movement | `nota-phaser` or `nota-flanger` on hats and pads | `nota-phaser.sync` on |
| Space | `nota-reverb` on a return | short rooms, dry overall |
| Echoes | `nota-delay` on a return | 1/8 or 1/16, low feedback |

## Plug-in alternatives

Nota's built-ins cover the palette, including the vocoder. No plug-in skill is required.

## Arrangement

- **Density:** 4–7 elements.
- **Energy curve:** steady grooves with breaks; no big builds.
- **Variation:** drum-machine fills, a bass variation every 8 bars, vocoder phrases as hooks.

## Mix and loudness targets

- **Dry and punchy:** little reverb; the machine sound is upfront.
- **Kick boom:** the long kick decay and the bass share 50–100 Hz; shorten bass notes or
  sidechain.
- **Low end:** mono below 120 Hz (`nota-utility.Mono Below`).
- **Master:** `nota-ceiling` at −1 dBTP after light compression.
- **Loudness:** −9 to −7 LUFS integrated; −10 to −9 for streaming. Check with `nota-level`.

## Common mistakes

- **Four-on-the-floor kick:** electro is syncopated.
- **Too much reverb:** it loses the tight machine feel.
- **Humanised timing:** robotic precision is part of the style.
- **Lush chords everywhere:** keep harmony sparse.
